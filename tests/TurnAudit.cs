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
            Check(TurnUsage.Record(folder,id,true,false,capture),"new pending settlement signals balance refresh");
            Check(!File.Exists(stalePeer),"state transitions still clean up expired files");
            Check(File.Exists(unrelated),"State cleanup must preserve unrelated files");
            TurnUsage.Record(folder,id,false,true,capture,-1,false);
            Check(!TurnUsage.Record(folder,id,true,false,capture),"repeat stop must not trigger another refresh");
            Check(TurnUsage.Record(folder,id,true,true,capture),"final settlement signals fresh balance");
            var notes=Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).ToArray();
            Check(reads==3 && notes.Length==2 && notes.Any(n=>n.Contains("每周额度 · 3%")),"background continuation must retain the first sample");

            Func<TurnUsage.Sample> unexpected=()=>{throw new Exception("unexpected account refresh");};
            TurnUsage.Record(folder,id,false,true,unexpected,10);
            TurnUsage.Record(folder,id,true,true,unexpected);
            Check(Directory.GetFiles(folder,"*.notice").Length==2,"replayed hooks must not reopen an already settled turn");
            TurnUsage.Record(folder,id,false,true,unexpected,-1,false);
            TurnUsage.Record(folder,id,true,true,unexpected);
            Check(Directory.GetFiles(folder,"*.notice").Select(File.ReadAllText).Any(n=>n.Contains("缺少可比较的余额")),"missed turn start must report missing baseline");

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
            Check(peerNotes.Length==2 && peerNotes.Count(n=>n.Contains("待结算"))==1,
                "unusable baselines report both pending and final status without refreshing");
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
    }
}
