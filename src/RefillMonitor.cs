using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal sealed class RefillEvent {
    internal Quota.Period Period;
    internal string Id;
    internal string Label;
    internal DateTimeOffset? ResetTime;
}

internal sealed class RefillMonitor {
    internal const decimal FullThreshold=0.9999m;
    static readonly int[] ProbeBackoffSeconds=new[]{8,30,60,120,300,600};

    public sealed class TrackedBucket {
        public string Key,Id,Window,Label,ResetUtc,LastNotifiedReset;
        public bool Depleted;
        public decimal LastFraction;
        public int PeriodCode;
        public string NextProbeUtc;
        public int ProbeCount;
    }

    readonly string statePath;
    readonly object sync=new object();
    readonly Dictionary<string,TrackedBucket> buckets=new Dictionary<string,TrackedBucket>(StringComparer.OrdinalIgnoreCase);
    bool loaded;
    DateTimeOffset? cachedNextProbe;

    internal RefillMonitor(string statePath=null){
        this.statePath=statePath;
    }

    void RefreshNextProbeLocked(){
        DateTimeOffset? earliest=null;
        foreach(var item in buckets.Values){
            DateTimeOffset due;
            if(!item.Depleted || string.IsNullOrEmpty(item.NextProbeUtc) || !Quota.TryReset(item.NextProbeUtc,out due))continue;
            if(!earliest.HasValue || due<earliest.Value)earliest=due;
        }
        cachedNextProbe=earliest;
    }

    static string KeyOf(Quota.Entry entry){
        string id=string.IsNullOrEmpty(entry.Id)?entry.Label:entry.Id;
        return (id??"")+"|"+(entry.Window??"");
    }

    static string FriendlyLabel(Quota.Period period,string fallback){
        if(period==Quota.Period.FiveHours)return "五小时额度";
        if(period==Quota.Period.Weekly)return "每周额度";
        return string.IsNullOrWhiteSpace(fallback)?"套餐额度":fallback;
    }

    void EnsureLoaded(){
        if(loaded)return;
        loaded=true;
        if(string.IsNullOrEmpty(statePath) || !File.Exists(statePath))return;
        try{
            var saved=new JavaScriptSerializer().Deserialize<List<TrackedBucket>>(File.ReadAllText(statePath));
            if(saved==null)return;
            foreach(var item in saved){
                if(item==null || string.IsNullOrWhiteSpace(item.Key))continue;
                buckets[item.Key]=item;
            }
        }catch(Exception){}
        RefreshNextProbeLocked();
    }

    void SaveLocked(){
        if(string.IsNullOrEmpty(statePath))return;
        string tmp=statePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(statePath));
            string json=new JavaScriptSerializer().Serialize(buckets.Values.ToList());
            try{
                File.WriteAllText(tmp,json);
                if(File.Exists(statePath))File.Replace(tmp,statePath,null);else File.Move(tmp,statePath);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }

    internal List<RefillEvent> Observe(List<Quota.Group> groups,DateTimeOffset now){
        var events=new List<RefillEvent>();
        if(groups==null || groups.Count==0)return events;
        lock(sync){
            EnsureLoaded();
            bool dirty=false;
            foreach(var group in groups){
                if(group==null || group.Entries==null)continue;
                foreach(var entry in group.Entries){
                    if(entry==null || !entry.Fraction.HasValue)continue;
                    decimal fraction=entry.Fraction.Value;
                    string key=KeyOf(entry);
                    if(key=="|")continue;
                    var period=Quota.PeriodOf(entry.Window,entry.Label,entry.Id);
                    string label=FriendlyLabel(period,entry.Label);
                    DateTimeOffset parsedReset;
                    bool hasReset=Quota.TryReset(entry.RawReset,out parsedReset);
                    string resetIso=hasReset?parsedReset.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture):"";
                    TrackedBucket state;
                    if(!buckets.TryGetValue(key,out state)){
                        state=new TrackedBucket{Key=key};
                        buckets[key]=state;
                        dirty=true;
                    }
                    state.Id=entry.Id??"";
                    state.Window=entry.Window??"";
                    state.Label=label;
                    state.PeriodCode=(int)period;
                    if(fraction<FullThreshold){
                        bool resetChanged=!string.Equals(state.ResetUtc,resetIso,StringComparison.Ordinal);
                        bool newlyDepleted=!state.Depleted;
                        if(newlyDepleted || state.LastFraction!=fraction || resetChanged)dirty=true;
                        state.Depleted=true;
                        state.LastFraction=fraction;
                        state.ResetUtc=resetIso;
                        if(hasReset){
                            // Only (re)schedule probes on a new reset window or fresh depletion; never restart an exhausted probe sequence for the same reset.
                            if(resetChanged || newlyDepleted || (string.IsNullOrEmpty(state.NextProbeUtc) && state.ProbeCount==0)){
                                var target=parsedReset>now?parsedReset.AddSeconds(ProbeBackoffSeconds[0]):now.AddSeconds(ProbeBackoffSeconds[0]);
                                state.NextProbeUtc=target.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
                                state.ProbeCount=0;
                                dirty=true;
                            }
                        }else if(state.NextProbeUtc!=null || state.ProbeCount!=0){
                            state.NextProbeUtc=null;
                            state.ProbeCount=0;
                            dirty=true;
                        }
                    }else{
                        // Suppress only intra-window jitter before the already-notified reset boundary;
                        // once the reset time passes, advances, or is cleared upon refill, always notify.
                        bool duplicate=resetIso!="" && hasReset && now<parsedReset &&
                            string.Equals(state.LastNotifiedReset,resetIso,StringComparison.Ordinal);
                        if(state.Depleted && !duplicate){
                            events.Add(new RefillEvent{
                                Period=period,
                                Id=state.Id,
                                Label=label,
                                ResetTime=hasReset?(DateTimeOffset?)parsedReset:null
                            });
                            if(resetIso!="")state.LastNotifiedReset=resetIso;
                            dirty=true;
                        }
                        if(state.Depleted || state.LastFraction!=fraction || state.NextProbeUtc!=null || state.ProbeCount!=0 || !string.Equals(state.ResetUtc,resetIso,StringComparison.Ordinal)){
                            state.Depleted=false;
                            state.LastFraction=fraction;
                            state.ResetUtc=resetIso;
                            state.NextProbeUtc=null;
                            state.ProbeCount=0;
                            dirty=true;
                        }
                    }
                }
            }
            if(dirty){RefreshNextProbeLocked();SaveLocked();}
        }
        return events.OrderBy(e=>e.Period).ToList();
    }

    internal bool ShouldProbe(DateTimeOffset now){
        lock(sync){
            EnsureLoaded();
            return cachedNextProbe.HasValue && now>=cachedNextProbe.Value;
        }
    }

    internal void MarkProbeStarted(DateTimeOffset now){
        lock(sync){
            EnsureLoaded();
            bool dirty=false;
            foreach(var item in buckets.Values){
                DateTimeOffset due;
                if(!item.Depleted || string.IsNullOrEmpty(item.NextProbeUtc) ||
                   !Quota.TryReset(item.NextProbeUtc,out due) || now<due)continue;
                item.ProbeCount++;
                if(item.ProbeCount<ProbeBackoffSeconds.Length){
                    item.NextProbeUtc=now.AddSeconds(ProbeBackoffSeconds[item.ProbeCount]).ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
                }else{
                    item.NextProbeUtc=null;
                }
                dirty=true;
            }
            if(dirty){RefreshNextProbeLocked();SaveLocked();}
        }
    }

    internal static string FormatToastTitle(List<RefillEvent> events){
        return "反重力猫猫 · 额度回满啦！";
    }

    internal static string FormatToastBody(List<RefillEvent> events){
        if(events==null || events.Count==0)return "套餐额度已满血回满（100%），可以继续火力全开啦～";
        string names=string.Join("、",events.Select(e=>e.Label).Distinct().ToArray());
        return names+"已满血回满（100%），可以继续火力全开啦～";
    }

    internal static string FormatBubbleText(List<RefillEvent> events){
        if(events==null || events.Count==0)return "额度回满啦！\n已恢复至 100%";
        string names=string.Join("、",events.Select(e=>e.Label).Distinct().ToArray());
        return "额度回满啦！\n"+names+"已恢复至 100%";
    }
}
