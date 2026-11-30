using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal static class TurnUsage {
    static readonly Regex StateName=new Regex(@"^(?:[a-f0-9]{32}\.turn|[0-9]{19}-[a-f0-9]{32}\.notice)(?:\.[a-f0-9]{32}\.tmp)?\z",RegexOptions.CultureInvariant);
    public sealed class Bucket {
        public string Id,Window,Label,Reset;
        public bool Percent;
        public decimal Value;
    }
    public sealed class Sample {
        public int HostPid;
        public List<Bucket> Buckets=new List<Bucket>();
    }
    public sealed class Turn {
        public Sample Before;
        public bool Shared,Waiting,Closed;
        public int StartStep=-1;
    }
    static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "QuotaBuddy","turns-"+Process.GetCurrentProcess().SessionId);
    static readonly string MutexName=@"Local\QuotaBuddyTurns-"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
    internal static readonly string BalanceChangedName=MutexName+"-BalanceChanged";
    internal const string ResetPrefix="重置时间 ";
    internal const string RemainingPrefix="剩余 ";

    static string FormatValue(decimal value,bool percent){
        if(!percent)return value.ToString("G29",CultureInfo.InvariantCulture)+" 额度单位";
        if(value>0 && value<0.01m)return "<0.01%";
        if(value<100 && value>99.99m)return ">99.99%";
        return value.ToString("0.##",CultureInfo.InvariantCulture)+"%";
    }

    internal static Sample Parse(string json,int pid){
        var sample=new Sample{HostPid=pid};
        foreach(var entry in Quota.Groups(json).SelectMany(group=>group.Entries)){
            if(entry.Id=="" || sample.Buckets.Any(b=>b.Id==entry.Id && b.Window==entry.Window))continue;
            sample.Buckets.Add(new Bucket{Id=entry.Id,Window=entry.Window,Label=entry.Label,Reset=entry.RawReset,
                Percent=entry.Fraction.HasValue,Value=entry.Remaining});
        }
        return sample;
    }
    static Sample Capture(){
        try{
            using(var self=Process.GetCurrentProcess()){
                int pid=0;IntPtr window=IntPtr.Zero;
                foreach(var p in Process.GetProcessesByName("Antigravity"))using(p){
                    if(p.SessionId!=self.SessionId || p.MainWindowHandle==IntPtr.Zero)continue;
                    if(window!=IntPtr.Zero)return null;
                    window=p.MainWindowHandle;pid=p.Id;
                }
                if(window==IntPtr.Zero)return null;
                Sample sample=null;
                Quota.Read(window,2200,json=>{sample=Parse(json,pid);return "";});
                return sample;
            }
        }catch(Exception){return null;}
    }
    static bool HasBuckets(Sample sample){
        return sample!=null && sample.Buckets!=null && sample.Buckets.Count>0;
    }
    static bool SameReset(string first,string second){
        if(first==second)return true;
        DateTimeOffset a,b;
        return Quota.TryReset(first,out a) && Quota.TryReset(second,out b) && a==b;
    }
    internal static string Difference(Turn turn,Sample after){
        if(turn.Shared)return "有对话并行，无法单独计算本轮消耗。";
        var before=turn.Before;
        if(!HasBuckets(before) || !HasBuckets(after) || after.HostPid!=before.HostPid)
            return "缺少可比较的余额，无法计算本轮消耗。";
        var changes=new List<string>();bool skipped=after.Buckets.Count!=before.Buckets.Count;
        foreach(var item in before.Buckets.Select(b=>new {Bucket=b,Cycle=Quota.PeriodOf(b.Window,b.Label,b.Id)}).OrderBy(x=>x.Cycle)){
            var b=item.Bucket;
            var end=after.Buckets.Find(x=>x.Id==b.Id && x.Window==b.Window);
            if(end==null || b.Percent!=end.Percent || !SameReset(b.Reset,end.Reset) || end.Value>b.Value){skipped=true;continue;}
            decimal used=b.Value-end.Value;
            if(used==0)continue;
            string label=item.Cycle==Quota.Period.FiveHours?"五小时额度":item.Cycle==Quota.Period.Weekly?"每周额度":b.Label;
            changes.Add(label+" · "+(used<0.01m?"<0.01":used.ToString("0.##",CultureInfo.InvariantCulture))+(b.Percent?"%":" 额度单位"));
            changes.Add(RemainingPrefix+FormatValue(end.Value,b.Percent));
            DateTimeOffset reset;
            if(Quota.TryReset(end.Reset,out reset))changes.Add(ResetPrefix+reset.ToString("o",CultureInfo.InvariantCulture));
        }
        if(changes.Count==0)return skipped?"额度已刷新或分组有变化，无法计算本轮消耗。":"本轮额度暂未观察到扣减。";
        return "本轮消耗\n"+string.Join("\n",changes)+(skipped?"\n部分额度无法比较。":"");
    }
    internal static void HandleHook(string input,bool end){
        var meta=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(input);
        Guid id;
        if(!Guid.TryParse(Quota.Text(meta,"conversationId"),out id))return;
        var expected=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@".gemini\antigravity\brain",id.ToString("D"),@".system_generated\logs\transcript.jsonl");
        string transcript=Quota.Text(meta,"transcriptPath");
        if(transcript.StartsWith("~/") || transcript.StartsWith(@"~\"))transcript=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),transcript.Substring(2));
        if(transcript=="" || !string.Equals(Path.GetFullPath(transcript),expected,StringComparison.OrdinalIgnoreCase))return;
        using(var gate=new Mutex(false,MutexName)){
            try{if(!gate.WaitOne(7000))return;}catch(AbandonedMutexException){}
            int startStep=-1,step;
            bool firstInvocation=Quota.Text(meta,"invocationNum")=="0";
            if(firstInvocation && int.TryParse(Quota.Text(meta,"initialNumSteps"),out step))startStep=step;
            try{
                if(Record(Folder,id,end,!Equals(Quota.Get(meta,"fullyIdle"),false),Capture,startStep,firstInvocation)){
                    EventWaitHandle signal;
                    if(EventWaitHandle.TryOpenExisting(BalanceChangedName,out signal))using(signal)signal.Set();
                }
            }
            finally{gate.ReleaseMutex();}
        }
    }
    static void Write(string path,string contents){
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,contents);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static bool AlreadyHandled(Turn turn,bool end,bool idle,int startStep,bool firstInvocation){
        if(turn==null)return false;
        if(end)return turn.Closed || (turn.Waiting && !idle);
        if(turn.Closed)return firstInvocation && startStep>=0 && turn.StartStep==startStep;
        return !firstInvocation || startStep<0 || turn.StartStep==startStep;
    }
    static Turn ReadTurn(string path,JavaScriptSerializer json){
        string contents=File.ReadAllText(path);
        try{return json.Deserialize<Turn>(contents);}
        catch(ArgumentException){return null;}
        catch(InvalidOperationException){return null;}
        catch(FormatException){return null;}
        catch(OverflowException){return null;}
    }
    // True when this hook commits a new settlement (pending or final).
    internal static bool Record(string folder,Guid id,bool end,bool idle,Func<Sample> capture,int startStep=-1,bool firstInvocation=true){
        var now=DateTime.UtcNow;
        var cutoff=now.AddDays(-1);
        var json=new JavaScriptSerializer();
        string path=Path.Combine(folder,id.ToString("N")+".turn");
        var current=new FileInfo(path);
        var turn=current.Exists && current.LastWriteTimeUtc>=cutoff?ReadTurn(path,json):null;
        if(AlreadyHandled(turn,end,idle,startStep,firstInvocation))return false;

        var directory=Directory.CreateDirectory(folder);
        foreach(var file in directory.EnumerateFiles()){
            if(!StateName.IsMatch(file.Name) || file.LastWriteTimeUtc>=cutoff)continue;
            try{file.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        if(!end){
            var fresh=new Turn{Shared=turn!=null && turn.Waiting,StartStep=startStep};
            bool unknownPeer=false;
            foreach(var other in Directory.GetFiles(folder,"*.turn")){
                if(other==path || !StateName.IsMatch(Path.GetFileName(other)) || File.GetLastWriteTimeUtc(other)<cutoff)continue;
                var peer=ReadTurn(other,json);
                if(peer==null){unknownPeer=true;continue;}
                if(peer.Closed)continue;
                fresh.Shared=true;
                if(!peer.Shared){peer.Shared=true;Write(other,json.Serialize(peer));}
            }
            // A continuation first observed mid-turn has no valid starting balance.
            if(firstInvocation && !fresh.Shared && !unknownPeer)fresh.Before=capture();
            Write(path,json.Serialize(fresh));return false;
        }
        if(turn==null)turn=new Turn();
        var after=!turn.Shared && HasBuckets(turn.Before)?capture():null;
        string result=Difference(turn,after);
        if(!idle)result+="\n后台仍在运行，最终额度待结算。";
        turn.Waiting=!idle;turn.Closed=idle;
        if(idle)turn.Before=null;
        Write(path,json.Serialize(turn));
        Write(Path.Combine(folder,now.Ticks.ToString("D19")+"-"+Guid.NewGuid().ToString("N")+".notice"),
            result+"\n会话 "+id.ToString("N").Substring(0,8));
        return true;
    }
    internal static string NextNotice(){
        try{
            if(!Directory.Exists(Folder))return null;
            foreach(string path in Directory.GetFiles(Folder,"*.notice").OrderBy(x=>x,StringComparer.Ordinal)){
                if(!StateName.IsMatch(Path.GetFileName(path)))continue;
                if(File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddHours(-1)){File.Delete(path);continue;}
                string text=File.ReadAllText(path);File.Delete(path);return text;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
}
