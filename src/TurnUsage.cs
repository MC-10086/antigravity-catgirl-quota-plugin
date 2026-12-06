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
    static readonly Regex StateName=new Regex(@"^(?:[a-f0-9]{32}\.turn|[0-9]{19}-[a-f0-9]{32}\.(?:notice|say))(?:\.[a-f0-9]{32}\.tmp)?\z",RegexOptions.CultureInvariant);
    public sealed class SayRequest {
        public string Message;
        public bool Sound,Toast;
        public int DurationSeconds;
    }
    public sealed class Bucket {
        public string Id,Window,Label,Reset,GroupName;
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
        public int ServerPid;
    }
    static readonly TimeSpan PeerActiveWindow=TimeSpan.FromMinutes(5);
    static readonly TimeSpan WaitingActiveWindow=TimeSpan.FromMinutes(15);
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

    internal static Sample Parse(string json,int pid){ return Parse(json,pid,false); }
    internal static Sample Parse(string json,int pid,bool includeAllModels){
        var sample=new Sample{HostPid=pid};
        foreach(var entry in Quota.Groups(json,includeAllModels).SelectMany(group=>group.Entries)){
            if(entry.Id=="" || sample.Buckets.Any(b=>b.Id==entry.Id && b.Window==entry.Window))continue;
            sample.Buckets.Add(new Bucket{Id=entry.Id,Window=entry.Window,Label=entry.Label,Reset=entry.RawReset,
                GroupName=entry.GroupName??"",Percent=entry.Fraction.HasValue,Value=entry.Remaining});
        }
        return sample;
    }
    static Sample Capture(){
        try{
            bool includeAll=AlertSettings.Load(AlertSettings.DefaultPath).ShowAllModels;
            using(var self=Process.GetCurrentProcess()){
                Sample sample=null;
                Quota.ReadForSession(self.SessionId,7500,(json,serverPid)=>{sample=Parse(json,serverPid,includeAll);return "";});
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
        string status;
        List<UsageHistory.BucketDelta> deltas;
        return Analyze(turn,after,out status,out deltas);
    }
    internal static string Analyze(Turn turn,Sample after,out string status,out List<UsageHistory.BucketDelta> deltas){
        deltas=new List<UsageHistory.BucketDelta>();
        if(turn.Shared){status="parallel";return "有对话并行，无法单独计算本轮消耗。";}
        var before=turn.Before;
        if(!HasBuckets(before) || !HasBuckets(after) || after.HostPid!=before.HostPid){
            status="missing";
            return "缺少可比较的余额，无法计算本轮消耗。";
        }
        var changes=new List<string>();bool skipped=after.Buckets.Count!=before.Buckets.Count;
        foreach(var item in before.Buckets.Select(b=>new {Bucket=b,Cycle=Quota.PeriodOf(b.Window,b.Label,b.Id)}).OrderBy(x=>x.Cycle)){
            var b=item.Bucket;
            var end=after.Buckets.Find(x=>x.Id==b.Id && x.Window==b.Window);
            if(end==null || b.Percent!=end.Percent || !SameReset(b.Reset,end.Reset) || end.Value>b.Value){skipped=true;continue;}
            decimal used=b.Value-end.Value;
            if(used==0)continue;
            string label=Quota.FriendlyBucketLabel(item.Cycle,b.GroupName,b.Id,b.Label);
            changes.Add(label+" · "+(used<0.01m?"<0.01":used.ToString("0.##",CultureInfo.InvariantCulture))+(b.Percent?"%":" 额度单位"));
            changes.Add(RemainingPrefix+FormatValue(end.Value,b.Percent));
            DateTimeOffset reset;
            if(Quota.TryReset(end.Reset,out reset))changes.Add(ResetPrefix+reset.ToString("o",CultureInfo.InvariantCulture));
            deltas.Add(new UsageHistory.BucketDelta{
                Id=b.Id??"",Group=b.GroupName??"",Label=label,PeriodCode=(int)item.Cycle,
                Percent=b.Percent,Used=used,Remaining=end.Value
            });
        }
        if(changes.Count==0){
            status=skipped?"reset":"zero";
            return skipped?"额度已刷新或分组有变化，无法计算本轮消耗。":"本轮额度暂未观察到扣减。";
        }
        status="ok";
        return "本轮消耗\n"+string.Join("\n",changes)+(skipped?"\n部分额度无法比较。":"");
    }
    static string ExpandHome(string path,string userProfile){
        if(string.IsNullOrWhiteSpace(path))return "";
        if(path.StartsWith("~/") || path.StartsWith(@"~\"))
            path=Path.Combine(userProfile,path.Substring(2));
        try{return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);}
        catch(ArgumentException){return "";}
        catch(NotSupportedException){return "";}
        catch(PathTooLongException){return "";}
    }
    internal static bool IsDesktopConversation(IDictionary<string,object> meta,Guid id,string userProfile){
        string brainDir=Path.GetFullPath(Path.Combine(userProfile,@".gemini\antigravity\brain",id.ToString("D")))
            .TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
        string brainPrefix=brainDir+Path.DirectorySeparatorChar;
        string rawTranscript=Quota.Text(meta,"transcriptPath");
        if(!string.IsNullOrWhiteSpace(rawTranscript)){
            string transcript=ExpandHome(rawTranscript,userProfile);
            return transcript!="" &&
                   transcript.StartsWith(brainPrefix,StringComparison.OrdinalIgnoreCase) &&
                   transcript.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase);
        }
        string artifacts=ExpandHome(Quota.Text(meta,"artifactDirectoryPath"),userProfile);
        return artifacts!="" &&
               (string.Equals(artifacts,brainDir,StringComparison.OrdinalIgnoreCase) ||
                artifacts.StartsWith(brainPrefix,StringComparison.OrdinalIgnoreCase));
    }
    static bool TryIntField(IDictionary<string,object> meta,string key,int omittedDefault,out int value){
        object raw;
        if(meta==null || !meta.TryGetValue(key,out raw) || raw==null){
            value=omittedDefault;
            return true;
        }
        return int.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Integer,CultureInfo.InvariantCulture,out value);
    }
    internal static bool WithHistoryLock(Func<bool> action){return WithMutex(action);}
    static bool WithMutex(Func<bool> action){
        using(var gate=new Mutex(false,MutexName)){
            try{if(!gate.WaitOne(7000))return false;}catch(AbandonedMutexException){}
            try{return action();}
            finally{gate.ReleaseMutex();}
        }
    }
    static void SignalBalanceChanged(){
        EventWaitHandle signal;
        if(EventWaitHandle.TryOpenExisting(BalanceChangedName,out signal))using(signal)signal.Set();
    }
    static readonly object ServerPidLock=new object();
    static int cachedServerPid;
    static DateTime cachedServerPidAt;
    static int CurrentServerPid(bool allowCache){
        if(allowCache){
            lock(ServerPidLock){
                if(DateTime.UtcNow-cachedServerPidAt<TimeSpan.FromSeconds(15))return cachedServerPid;
            }
        }
        int pid=0;
        try{using(var self=Process.GetCurrentProcess())pid=Quota.FindActiveServerPid(self.SessionId);}
        catch(Exception){pid=0;}
        lock(ServerPidLock){cachedServerPid=pid;cachedServerPidAt=DateTime.UtcNow;}
        return pid;
    }
    internal static bool IsTurnActive(Turn turn,DateTime fileLastWriteUtc,DateTime nowUtc,int currentServerPid){
        if(turn==null || turn.Closed)return false;
        if(currentServerPid>0 && turn.ServerPid>0 && turn.ServerPid!=currentServerPid)return false;
        var window=turn.Waiting?WaitingActiveWindow:PeerActiveWindow;
        return nowUtc-fileLastWriteUtc<=window;
    }
    internal static void HandleHook(string input,bool end){
        ProcessHook(input,end,Folder,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),Capture,WithMutex,SignalBalanceChanged,CurrentServerPid(false),UsageHistory.DefaultPath);
    }
    internal static bool ProcessHook(string input,bool end,string folder,string userProfile,Func<Sample> capture,
        Func<Func<bool>,bool> locked,Action onSettled,int serverPid=0,string historyPath=null){
        if(string.IsNullOrWhiteSpace(input))return false;
        var meta=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(input);
        Guid id;
        if(meta==null || !Guid.TryParse(Quota.Text(meta,"conversationId"),out id))return false;
        if(!IsDesktopConversation(meta,id,userProfile))return false;
        return locked(()=>{
            int startStep=-1,invocation,step;
            bool firstInvocation=!end && TryIntField(meta,"invocationNum",0,out invocation) && invocation==0;
            if(firstInvocation && TryIntField(meta,"initialNumSteps",0,out step) && step>=0)startStep=step;
            bool idle=!end || (meta.ContainsKey("fullyIdle")
                ?!Equals(meta["fullyIdle"],false)
                :!(meta.ContainsKey("terminationReason") || meta.ContainsKey("executionNum")));
            string modelName=null;
            if(end && idle && !string.IsNullOrEmpty(historyPath)){
                string rawModel=Quota.Text(meta,"model");
                if(string.IsNullOrWhiteSpace(rawModel))rawModel=Quota.Text(meta,"modelName");
                if(string.IsNullOrWhiteSpace(rawModel))rawModel=Quota.Text(meta,"modelId");
                if(!string.IsNullOrWhiteSpace(rawModel)){
                    modelName=UsageHistory.FormatModelName(rawModel);
                }else{
                    string transcript=ExpandHome(Quota.Text(meta,"transcriptPath"),userProfile);
                    string artifacts=ExpandHome(Quota.Text(meta,"artifactDirectoryPath"),userProfile);
                    modelName=UsageHistory.ReadModelFromTranscript(transcript,artifacts);
                }
            }
            if(!Record(folder,id,end,idle,capture,startStep,firstInvocation,serverPid,historyPath,modelName))return false;
            if(onSettled!=null)onSettled();
            return true;
        });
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
    internal static bool Record(string folder,Guid id,bool end,bool idle,Func<Sample> capture,int startStep=-1,bool firstInvocation=true,int serverPid=0,string historyPath=null,string modelName=null){
        var now=DateTime.UtcNow;
        var cutoff=now.AddDays(-1);
        var json=new JavaScriptSerializer();
        string path=Path.Combine(folder,id.ToString("N")+".turn");
        var current=new FileInfo(path);
        var turn=current.Exists && current.LastWriteTimeUtc>=cutoff?ReadTurn(path,json):null;
        if(turn!=null && !end){
            bool restarted=serverPid>0 && turn.ServerPid>0 && turn.ServerPid!=serverPid;
            // Discard an abandoned unclosed turn only when a fresh invocation begins;
            // a mid-turn continuation after a long (>5m) tool/thinking step must keep its baseline.
            if(restarted || (firstInvocation && !turn.Closed && !IsTurnActive(turn,current.LastWriteTimeUtc,now,serverPid)))turn=null;
        }
        if(AlreadyHandled(turn,end,idle,startStep,firstInvocation)){
            // Heartbeat only genuinely open turns on continuation invocations; never extend a closed turn's mtime.
            if(!end && turn!=null && !turn.Closed){
                try{File.SetLastWriteTimeUtc(path,now);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return false;
        }

        var directory=Directory.CreateDirectory(folder);
        foreach(var file in directory.EnumerateFiles()){
            if(!StateName.IsMatch(file.Name) || file.LastWriteTimeUtc>=cutoff)continue;
            try{file.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        if(!end){
            bool resumingWaiting=turn!=null && turn.Waiting && IsTurnActive(turn,current.LastWriteTimeUtc,now,serverPid);
            var fresh=resumingWaiting
                ?new Turn{Before=turn.Before,Shared=turn.Shared,StartStep=startStep,ServerPid=turn.ServerPid!=0?turn.ServerPid:serverPid}
                :new Turn{StartStep=startStep,ServerPid=serverPid};
            bool unknownPeer=false;
            var corruptCutoff=now.Subtract(PeerActiveWindow);
            foreach(var other in Directory.EnumerateFiles(folder,"*.turn")){
                if(string.Equals(other,path,StringComparison.OrdinalIgnoreCase) || !StateName.IsMatch(Path.GetFileName(other)))continue;
                var peerMtime=File.GetLastWriteTimeUtc(other);
                if(peerMtime<cutoff)continue;
                var peer=ReadTurn(other,json);
                if(peer==null){
                    if(peerMtime>=corruptCutoff)unknownPeer=true;
                    continue;
                }
                if(!IsTurnActive(peer,peerMtime,now,serverPid))continue;
                fresh.Shared=true;
                if(!peer.Shared){
                    peer.Shared=true;
                    Write(other,json.Serialize(peer));
                    // Marking a peer shared must never refresh its own activity clock.
                    try{File.SetLastWriteTimeUtc(other,peerMtime);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }
            if(fresh.Shared)fresh.Before=null;
            // A continuation first observed mid-turn has no valid starting balance;
            // resuming a waiting turn on the same conversation keeps its original baseline.
            if(!resumingWaiting && firstInvocation && !fresh.Shared && !unknownPeer){
                fresh.Before=capture();
                if(fresh.ServerPid==0 && fresh.Before!=null)fresh.ServerPid=fresh.Before.HostPid;
            }
            Write(path,json.Serialize(fresh));return false;
        }
        if(turn==null)turn=new Turn();
        if(!idle){
            // Do not emit an interim notice while background tasks are still running;
            // keep the original baseline and notify once when the turn actually finishes.
            turn.Waiting=true;turn.Closed=false;
            if(turn.ServerPid==0)turn.ServerPid=serverPid!=0?serverPid:(turn.Before!=null?turn.Before.HostPid:0);
            Write(path,json.Serialize(turn));
            return false;
        }
        var after=!turn.Shared && HasBuckets(turn.Before)?capture():null;
        string status;
        List<UsageHistory.BucketDelta> deltas;
        string result=Analyze(turn,after,out status,out deltas);
        turn.Waiting=false;turn.Closed=true;
        if(turn.ServerPid==0)turn.ServerPid=serverPid!=0?serverPid:(after!=null?after.HostPid:0);
        turn.Before=null;
        Write(path,json.Serialize(turn));
        string shortId=id.ToString("N").Substring(0,8);
        string sessionTag="\n会话 "+shortId;
        foreach(string existing in Directory.EnumerateFiles(folder,"*.notice")){
            if(!StateName.IsMatch(Path.GetFileName(existing)))continue;
            try{
                if(File.ReadAllText(existing).EndsWith(sessionTag,StringComparison.Ordinal))File.Delete(existing);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        Write(Path.Combine(folder,now.Ticks.ToString("D19")+"-"+Guid.NewGuid().ToString("N")+".notice"),
            result+sessionTag);
        if(!string.IsNullOrEmpty(historyPath)){
            UsageHistory.Append(historyPath,new UsageHistory.Entry{
                TimestampUtc=now.ToString("o",CultureInfo.InvariantCulture),
                SessionId=shortId,
                Model=modelName??"",
                Status=status,
                Deltas=deltas
            });
        }
        return true;
    }
    internal static string NextNotice(){
        try{
            if(!Directory.Exists(Folder))return null;
            foreach(string path in Directory.EnumerateFiles(Folder,"*.notice").OrderBy(x=>x,StringComparer.Ordinal)){
                if(!StateName.IsMatch(Path.GetFileName(path)))continue;
                try{
                    if(File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddHours(-1)){File.Delete(path);continue;}
                    string text=File.ReadAllText(path);File.Delete(path);return text;
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    internal static bool HasActiveTurn(){return CountActiveTurns(Folder,DateTime.UtcNow,-1)>0;}
    internal static bool HasActiveTurn(string folder,DateTime utcNow,int currentServerPid=0){return CountActiveTurns(folder,utcNow,currentServerPid)>0;}
    internal static int CountActiveTurns(){return CountActiveTurns(Folder,DateTime.UtcNow,-1);}
    internal static int CountActiveTurns(string folder,DateTime utcNow,int currentServerPid=0){
        int count=0;
        try{
            if(!Directory.Exists(folder))return 0;
            var maxCutoff=utcNow.Subtract(WaitingActiveWindow);
            JavaScriptSerializer json=null;
            int resolvedPid=currentServerPid;
            foreach(string path in Directory.EnumerateFiles(folder,"*.turn")){
                if(!StateName.IsMatch(Path.GetFileName(path)))continue;
                var mtime=File.GetLastWriteTimeUtc(path);
                if(mtime<maxCutoff)continue;
                if(json==null)json=new JavaScriptSerializer();
                var turn=ReadTurn(path,json);
                if(turn==null || turn.Closed)continue;
                if(resolvedPid<0)resolvedPid=turn.ServerPid>0?CurrentServerPid(true):0;
                if(IsTurnActive(turn,mtime,utcNow,resolvedPid))count++;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return count;
    }
    internal static void EnqueueSay(SayRequest request){EnqueueSay(Folder,request);}
    internal static void EnqueueSay(string folder,SayRequest request){
        if(request==null || string.IsNullOrWhiteSpace(request.Message))return;
        try{
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,DateTime.UtcNow.Ticks.ToString("D19")+"-"+Guid.NewGuid().ToString("N")+".say");
            Write(file,new JavaScriptSerializer().Serialize(request));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static SayRequest NextSay(){return NextSay(Folder);}
    internal static SayRequest NextSay(string folder){
        try{
            if(!Directory.Exists(folder))return null;
            JavaScriptSerializer json=null;
            foreach(string path in Directory.EnumerateFiles(folder,"*.say").OrderBy(x=>x,StringComparer.Ordinal)){
                if(!StateName.IsMatch(Path.GetFileName(path)))continue;
                string raw;
                try{
                    if(File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddMinutes(-2)){File.Delete(path);continue;}
                    raw=File.ReadAllText(path);File.Delete(path);
                }catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
                if(json==null)json=new JavaScriptSerializer();
                try{
                    var req=json.Deserialize<SayRequest>(raw);
                    if(req!=null && !string.IsNullOrWhiteSpace(req.Message))return req;
                }catch(ArgumentException){}catch(InvalidOperationException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
}
