using System;
using System.IO;
using System.Linq;

internal static class TurnAudit {
    static void Check(bool condition,string label){
        if(!condition)throw new Exception(label);
    }
    static TurnUsage.Sample Balance(int amount){
        var sample=new TurnUsage.Sample{HostPid=43};
        sample.Buckets.Add(new TurnUsage.Bucket{Id="week",Label="week",Percent=true,Value=amount});
        return sample;
    }
    internal static void Run(){
        string folder=Path.Combine(Path.GetTempPath(),"quota-buddy-turn-audit-"+Guid.NewGuid().ToString("N"));
        Guid id=Guid.NewGuid(),peer=Guid.NewGuid();
        int reads=0;
        Func<TurnUsage.Sample> capture=()=>Balance(new[]{97,96,94}[reads++]);
        try{
            var before=Balance(97);var after=Balance(95);
            before.Buckets[0].Reset="2030-01-02T08:00:00+08:00";
            after.Buckets[0].Reset="2030-01-02T00:00:00.000Z";
            Check(TurnUsage.Difference(new TurnUsage.Turn{Before=before},after).Contains("每周额度 · 2%"),"equivalent reset timestamps");
            TurnUsage.Record(folder,id,false,true,capture,10);
            var stalePeer=Path.Combine(folder,peer.ToString("N")+".turn");
            File.WriteAllText(stalePeer,"expired state");
            File.SetLastWriteTimeUtc(stalePeer,DateTime.UtcNow.AddDays(-2));
            string unrelated=Path.Combine(folder,"personal.turn");
            File.WriteAllText(unrelated,"leave alone");File.SetLastWriteTimeUtc(unrelated,DateTime.UtcNow.AddDays(-2));
            TurnUsage.Record(folder,id,false,true,capture,10);
            TurnUsage.Record(folder,id,false,true,capture,-1,false);
            Check(File.Exists(stalePeer) && reads==1,"duplicate starts and continuations skip directory cleanup");
            Check(!TurnUsage.Record(folder,id,true,false,capture),"pending background stop stays silent until final completion");
            Check(!File.Exists(stalePeer) && reads==1 && Directory.GetFiles(folder,"*.notice").Length==0,"pending stop cleans expired files without capturing or emitting a premature notice");
            Check(File.Exists(unrelated),"State cleanup must preserve unrelated files");
            TurnUsage.Record(folder,id,false,true,capture,-1,false);
            Check(!TurnUsage.Record(folder,id,true,false,capture),"repeat pending stop must not emit a notice");
            Check(TurnUsage.Record(folder,id,true,true,capture),"final settlement signals fresh balance");
            var notes=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).ToArray();
            Check(reads==2 && notes.Length==1 && notes[0].Contains("每周额度 · 1%"),"background continuation retains first sample and emits exactly one notice");

            Func<TurnUsage.Sample> unexpected=()=>{throw new Exception("unexpected account refresh");};
            TurnUsage.Record(folder,id,false,true,unexpected,10);
            TurnUsage.Record(folder,id,true,true,unexpected);
            Check(Directory.GetFiles(folder,"*.notice").Length==1,"replayed hooks must not reopen an already settled turn");
            TurnUsage.Record(folder,id,false,true,unexpected,-1,false);
            TurnUsage.Record(folder,id,true,true,unexpected);
            var idNotes=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).ToArray();
            Check(idNotes.Length==1 && idNotes[0].Contains("缺少可比较的余额"),"new notice for same conversation replaces unconsumed older notice");

            TurnUsage.Record(folder,id,false,true,()=>Balance(70),20);
            TurnUsage.Record(folder,peer,false,true,unexpected,30);
            TurnUsage.Record(folder,id,true,true,unexpected);
            TurnUsage.Record(folder,peer,true,true,unexpected);
            Check(Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).Count(n=>n.Contains("并行"))==2,"both overlapping turns must decline attribution");

            var current=Path.Combine(folder,id.ToString("N")+".turn");
            File.SetLastWriteTimeUtc(current,DateTime.UtcNow.AddDays(-2));
            File.WriteAllText(stalePeer,"expired state");
            File.SetLastWriteTimeUtc(stalePeer,DateTime.UtcNow.AddDays(-2));
            bool captured=false;
            TurnUsage.Record(folder,id,false,true,()=>{captured=true;return Balance(80);},20);
            Check(captured && !File.Exists(stalePeer),"expired records neither suppress a new start nor mark it as shared");

            TurnUsage.Record(folder,id,true,true,()=>Balance(80));
            var noIds=TurnUsage.Parse(@"{""response"":{""buckets"":[{""displayName"":""Weekly Limit Remaining"",""remainingFraction"":0.9}]}}",43);
            Check(noIds.Buckets.Count==0,"a quota without a bucket ID has no comparable baseline");
            TurnUsage.Record(folder,peer,false,true,()=>noIds,31);
            TurnUsage.Record(folder,peer,true,false,unexpected);
            TurnUsage.Record(folder,peer,true,true,unexpected);
            var peerNotes=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText)
                .Where(n=>n.Contains(peer.ToString("N").Substring(0,8)) && n.Contains("缺少可比较的余额")).ToArray();
            Check(peerNotes.Length==1 && !peerNotes[0].Contains("待结算"),
                "unusable baseline emits only one final notice without refreshing");
            int nextStep=40;
            foreach(var corrupt in new[]{"{]","null"}){
                File.WriteAllText(stalePeer,corrupt);
                TurnUsage.Record(folder,id,false,true,unexpected,nextStep++);
                Check(TurnUsage.Record(folder,id,true,true,unexpected),"unknown peer still permits an unattributed notice");
                Check(TurnUsage.Record(folder,peer,true,true,unexpected),"damaged current state settles without inventing a baseline");
            }
        }finally{
            if(Directory.Exists(folder)){
                foreach(var file in Directory.GetFiles(folder))File.Delete(file);
                Directory.Delete(folder);
            }
        }
        RunHookParsingAudit();
        RunZombiePeerAudit();
    }
    static void RunZombiePeerAudit(){
        string folder=Path.Combine(Path.GetTempPath(),"quota-buddy-zombie-audit-"+Guid.NewGuid().ToString("N"));
        Guid zombie=Guid.NewGuid(),active=Guid.NewGuid(),third=Guid.NewGuid();
        try{
            // 1. An unclosed peer older than 5 minutes (e.g., reverted/canceled without Stop) must not poison a single new conversation.
            TurnUsage.Record(folder,zombie,false,true,()=>Balance(90),12,true,1001);
            string zombiePath=Path.Combine(folder,zombie.ToString("N")+".turn");
            File.SetLastWriteTimeUtc(zombiePath,DateTime.UtcNow.AddMinutes(-6));
            int calls=0;
            Func<TurnUsage.Sample> seq=()=>Balance(++calls==1?88:85);
            TurnUsage.Record(folder,active,false,true,seq,20,true,1001);
            TurnUsage.Record(folder,active,true,true,seq,-1,true,1001);
            var n1=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).Single();
            Check(calls==2 && n1.Contains("每周额度 · 3%") && !n1.Contains("并行"),
                "abandoned unclosed peer older than 5 min must not trigger false parallel attribution");
            foreach(var f in Directory.GetFiles(folder,"*.notice"))File.Delete(f);

            // 2. Marking a genuinely live peer as shared must preserve its original activity timestamp (never extend its lifetime).
            var peerOrigTime=DateTime.UtcNow.AddMinutes(-2);
            File.SetLastWriteTimeUtc(zombiePath,peerOrigTime);
            TurnUsage.Record(folder,third,false,true,()=>Balance(80),30,true,1001);
            var afterMtime=File.GetLastWriteTimeUtc(zombiePath);
            Check(Math.Abs((afterMtime-peerOrigTime).TotalSeconds)<2,"marking peer shared must preserve its mtime");

            // 3. An unclosed peer from an older language_server PID must be ignored immediately after restart.
            calls=0;
            TurnUsage.Record(folder,active,false,true,seq,25,true,2002);
            TurnUsage.Record(folder,active,true,true,seq,-1,true,2002);
            var n2=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).Single();
            Check(calls==2 && n2.Contains("每周额度 · 3%") && !n2.Contains("并行"),
                "unclosed peer from previous language_server PID must not cause false parallel after restart");
            foreach(var f in Directory.GetFiles(folder,"*.notice"))File.Delete(f);

            // 4. Same-conversation abandoned turn (>5 min old or older server PID) must not block a reverted turn with the same StartStep.
            calls=0;
            TurnUsage.Record(folder,zombie,false,true,seq,12,true,2002);
            TurnUsage.Record(folder,zombie,true,true,seq,-1,true,2002);
            var n3=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).Single();
            Check(calls==2 && n3.Contains("每周额度 · 3%"),
                "stale or pre-restart same-conversation turn must not suppress a fresh turn with identical StartStep");

            // 5. Replayed PreInvocation on an already-closed turn must not refresh its LastWriteTimeUtc,
            // while a continuation PreInvocation on an open turn must heartbeat its LastWriteTimeUtc.
            var oldClosedTime=DateTime.UtcNow.AddHours(-3);
            File.SetLastWriteTimeUtc(zombiePath,oldClosedTime);
            TurnUsage.Record(folder,zombie,false,true,()=>Balance(99),12,true,2002);
            Check(Math.Abs((File.GetLastWriteTimeUtc(zombiePath)-oldClosedTime).TotalSeconds)<2,
                "replayed start for closed turn must not extend its mtime");

            Guid live=Guid.NewGuid();
            string livePath=Path.Combine(folder,live.ToString("N")+".turn");
            TurnUsage.Record(folder,live,false,true,()=>Balance(90),50,true,2002);
            var staleStart=DateTime.UtcNow.AddMinutes(-3);
            File.SetLastWriteTimeUtc(livePath,staleStart);
            TurnUsage.Record(folder,live,false,true,()=>Balance(90),-1,false,2002);
            Check((DateTime.UtcNow-File.GetLastWriteTimeUtc(livePath)).TotalSeconds<5,
                "continuation invocation on open turn must refresh heartbeat mtime");

            // 6. A mid-turn continuation arriving >5 minutes after the previous invocation (e.g., long synchronous tool/thinking step)
            // must preserve the original baseline rather than resetting the turn with Before=null.
            File.SetLastWriteTimeUtc(livePath,DateTime.UtcNow.AddMinutes(-7));
            TurnUsage.Record(folder,live,false,true,()=>Balance(77),-1,false,2002);
            TurnUsage.Record(folder,live,true,true,()=>Balance(86),-1,true,2002);
            var nLong=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).Single(n=>n.Contains(live.ToString("N").Substring(0,8)));
            Check(nLong.Contains("每周额度 · 4%") && !nLong.Contains("缺少可比较的余额"),
                "mid-turn continuation after >5m step must retain original baseline");
        }finally{
            if(Directory.Exists(folder)){
                foreach(var file in Directory.GetFiles(folder))File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }
    static TurnUsage.Sample PairBalance(decimal fiveHour,decimal weekly){
        var sample=new TurnUsage.Sample{HostPid=16984};
        sample.Buckets.Add(new TurnUsage.Bucket{Id="gemini-5h",Window="5h",Label="Five Hour Limit Remaining 5h",Percent=true,Value=fiveHour,Reset="2030-01-02T13:00:08Z"});
        sample.Buckets.Add(new TurnUsage.Bucket{Id="gemini-weekly",Window="weekly",Label="Weekly Limit Remaining",Percent=true,Value=weekly,Reset="2030-01-08T13:20:13Z"});
        return sample;
    }
    static void RunHookParsingAudit(){
        string folder=Path.Combine(Path.GetTempPath(),"quota-buddy-hook-audit-"+Guid.NewGuid().ToString("N"));
        string home=@"C:\Users\TestUser";
        Guid id=Guid.NewGuid();
        string fullLog=Path.Combine(home,@".gemini\antigravity\brain",id.ToString("D"),@".system_generated\logs\transcript_full.jsonl");
        string compactLog=Path.Combine(home,@".gemini\antigravity\brain",id.ToString("D"),@".system_generated\logs\transcript.jsonl");
        string brainDir=Path.Combine(home,@".gemini\antigravity\brain",id.ToString("D"));
        var json=new System.Web.Script.Serialization.JavaScriptSerializer();
        Func<Func<bool>,bool> unlocked=fn=>fn();
        try{
            int reads=0,signals=0;
            Func<TurnUsage.Sample> capture=()=>{
                reads++;
                return reads==1?PairBalance(90m,95m):PairBalance(86m,94m);
            };
            // Proto3 omits zero invocationNum and initialNumSteps on a fresh conversation, and Antigravity 2.x sends transcript_full.jsonl.
            string startOmittedZero=json.Serialize(new{
                hookEventName="PreInvocation",
                conversationId=id.ToString("D"),
                transcriptPath=fullLog,
                artifactDirectoryPath=brainDir
            });
            Check(!TurnUsage.ProcessHook(startOmittedZero,false,folder,home,capture,unlocked,()=>signals++),"hook start does not signal yet");
            Check(reads==1 && Directory.Exists(folder),"transcript_full.jsonl with proto3 omitted invocationNum=0 must capture baseline");

            // Follow-up invocation inside the same turn must not recapture.
            string midTurn=json.Serialize(new{
                hookEventName="PreInvocation",
                conversationId=id.ToString("D"),
                transcriptPath=fullLog,
                invocationNum=2,
                initialNumSteps=0
            });
            Check(!TurnUsage.ProcessHook(midTurn,false,folder,home,capture,unlocked,()=>signals++),"mid-turn invocation skips settlement");
            Check(reads==1,"mid-turn invocation must not re-query quota");

            // Stop with proto3-omitted fullyIdle=false + terminationReason must keep waiting without popping a premature notice.
            string pendingStop=json.Serialize(new{
                hookEventName="Stop",
                conversationId=id.ToString("D"),
                transcriptPath=fullLog,
                terminationReason="NO_TOOL_CALL"
            });
            Check(!TurnUsage.ProcessHook(pendingStop,true,folder,home,capture,unlocked,()=>signals++),"pending stop does not signal or emit premature popup");
            Check(reads==1 && signals==0 && Directory.GetFiles(folder,"*.notice").Length==0,
                "pending stop keeps baseline and avoids duplicate mid-turn popup");

            // Background task wakeup on the SAME conversation in Antigravity 2.x fires PreInvocation with
            // omitted invocationNum=0 and an incremented initialNumSteps. It must resume the waiting turn
            // with its original baseline instead of misclassifying itself as a parallel conversation.
            string wakeupStart=json.Serialize(new{
                hookEventName="PreInvocation",
                conversationId=id.ToString("D"),
                transcriptPath=fullLog,
                initialNumSteps=42
            });
            Check(!TurnUsage.ProcessHook(wakeupStart,false,folder,home,capture,unlocked,()=>signals++),"wakeup PreInvocation does not settle");
            Check(reads==1,"wakeup from waiting turn must reuse original baseline without extra capture");

            // A second mid-turn background pause must also stay silent.
            Check(!TurnUsage.ProcessHook(pendingStop,true,folder,home,capture,unlocked,()=>signals++),"second pending stop stays silent");
            Check(Directory.GetFiles(folder,"*.notice").Length==0,"multiple background pauses never queue multiple popups");

            // Final stop with fullyIdle=true closes the turn and computes net delta from original baseline once.
            string finalStop=json.Serialize(new{
                hookEventName="Stop",
                conversationId=id.ToString("D"),
                transcriptPath=fullLog,
                terminationReason="NO_TOOL_CALL",
                fullyIdle=true
            });
            Check(TurnUsage.ProcessHook(finalStop,true,folder,home,capture,unlocked,()=>signals++),"final idle stop commits settlement");
            Check(reads==2 && signals==1,"final idle stop captures final sample and signals widget once");
            var allNotices=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).ToArray();
            Check(allNotices.Length==1 && allNotices[0].Contains("五小时额度 · 4%") && allNotices[0].Contains("每周额度 · 1%") && !allNotices[0].Contains("待结算") && !allNotices[0].Contains("并行"),
                "final stop after waiting wakeups emits strictly one cumulative notice without false parallel warning");

            // Reject non-desktop surfaces, mismatched conversation IDs, traversal paths, and invalid paths cleanly.
            Guid other=Guid.NewGuid();
            string[] rejectedPayloads=new[]{
                json.Serialize(new{conversationId=id.ToString("D"),transcriptPath=Path.Combine(home,@".gemini\antigravity-cli\brain",id.ToString("D"),@".system_generated\logs\transcript_full.jsonl")}),
                json.Serialize(new{conversationId=id.ToString("D"),transcriptPath=Path.Combine(home,@".gemini\antigravity-ide\brain",id.ToString("D"),@".system_generated\logs\transcript.jsonl")}),
                json.Serialize(new{conversationId=id.ToString("D"),transcriptPath=Path.Combine(home,@".gemini\antigravity\brain",other.ToString("D"),@".system_generated\logs\transcript_full.jsonl")}),
                json.Serialize(new{conversationId=id.ToString("D"),transcriptPath=Path.Combine(brainDir,@"..\..\antigravity-cli\brain",id.ToString("D"),"transcript.jsonl")}),
                json.Serialize(new{conversationId=id.ToString("D"),transcriptPath=Path.Combine(brainDir,"notes.txt")}),
                json.Serialize(new{conversationId=id.ToString("D"),transcriptPath="file:///bad|path"}),
                json.Serialize(new{conversationId=id.ToString("D"),transcriptPath="",artifactDirectoryPath=Path.Combine(home,@".gemini\antigravity-cli\brain",id.ToString("D"))})
            };
            foreach(string bad in rejectedPayloads){
                int beforeReads=reads;
                Check(!TurnUsage.ProcessHook(bad,false,folder,home,capture,unlocked,()=>signals++),"rejected hook must not settle");
                Check(reads==beforeReads,"rejected hook must not capture quota");
            }

            // Legacy transcript.jsonl, home-relative ~/ paths, and artifactDirectoryPath fallback must all be accepted.
            var metaCompact=new System.Collections.Generic.Dictionary<string,object>{{"transcriptPath",compactLog}};
            Check(TurnUsage.IsDesktopConversation(metaCompact,id,home),"legacy transcript.jsonl accepted");
            var metaTilde=new System.Collections.Generic.Dictionary<string,object>{{"transcriptPath","~/.gemini/antigravity/brain/"+id.ToString("D")+"/.system_generated/logs/transcript_full.jsonl"}};
            Check(TurnUsage.IsDesktopConversation(metaTilde,id,home),"home-relative ~/ transcript_full.jsonl accepted");
            var metaArtifactOnly=new System.Collections.Generic.Dictionary<string,object>{{"transcriptPath",""},{"artifactDirectoryPath",brainDir}};
            Check(TurnUsage.IsDesktopConversation(metaArtifactOnly,id,home),"artifactDirectoryPath fallback accepted when transcriptPath omitted");

            // Invalid non-numeric invocationNum must not be mistaken for firstInvocation.
            Guid third=Guid.NewGuid();
            string badInv=json.Serialize(new{
                conversationId=third.ToString("D"),
                transcriptPath=Path.Combine(home,@".gemini\antigravity\brain",third.ToString("D"),@".system_generated\logs\transcript_full.jsonl"),
                invocationNum="bad"
            });
            int readsBeforeBadInv=reads;
            TurnUsage.ProcessHook(badInv,false,folder,home,capture,unlocked,()=>signals++);
            Check(reads==readsBeforeBadInv,"invalid invocationNum must not trigger baseline capture");
        }finally{
            if(Directory.Exists(folder)){
                foreach(var file in Directory.GetFiles(folder))File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }
}
