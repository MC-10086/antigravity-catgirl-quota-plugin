using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Storage;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;

internal sealed class SoundClip {
    internal readonly string Path,Name;
    internal SoundClip(string path,string name){Path=path;Name=name;}
}

internal sealed class CustomSounds {
    readonly string folder;
    internal bool Enabled {get;private set;}
    internal SoundClip Press {get;private set;}
    internal SoundClip Release {get;private set;}
    internal CustomSounds(string folder){this.folder=folder;}
    internal void Load(){
        if(folder==null)return;
        bool safeToClean=false;
        try{
            var rows=File.ReadAllLines(Path.Combine(folder,"settings.txt"));
            Enabled=rows.Length==5 && rows[0]=="custom";
            Press=Enabled?ReadSlot(rows[1],rows[2]):null;
            Release=Enabled?ReadSlot(rows[3],rows[4]):null;
            safeToClean=true;
        }catch(FileNotFoundException){Enabled=false;Press=null;Release=null;safeToClean=true;}
        catch(DirectoryNotFoundException){Enabled=false;Press=null;Release=null;}
        catch(IOException){}catch(UnauthorizedAccessException){}
        if(safeToClean)CleanupOrphans();
    }
    void CleanupOrphans(){
        if(folder==null || !Directory.Exists(folder))return;
        try{
            foreach(string file in Directory.EnumerateFiles(folder,"*.wav")){
                string name=Path.GetFileName(file);
                Guid id;
                if(name.Length!=36 || !name.EndsWith(".wav",StringComparison.Ordinal) ||
                    !Guid.TryParseExact(name.Substring(0,32),"N",out id))continue;
                if(Press!=null && string.Equals(Press.Path,file,StringComparison.OrdinalIgnoreCase))continue;
                if(Release!=null && string.Equals(Release.Path,file,StringComparison.OrdinalIgnoreCase))continue;
                DeleteImported(file);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    SoundClip ReadSlot(string file,string name){
        Guid id;
        if(file.Length!=36 || !file.EndsWith(".wav",StringComparison.Ordinal) ||
            !Guid.TryParseExact(file.Substring(0,32),"N",out id))return null;
        var path=Path.Combine(folder,file);
        return File.Exists(path)?new SoundClip(path,name):null;
    }
    static void DeleteImported(string file){
        try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal async Task SaveAsync(bool enabled,SoundClip press,SoundClip release,CancellationToken cancel){
        Directory.CreateDirectory(folder);
        var created=new List<string>();
        var manifest=Path.Combine(folder,"settings.txt");
        var temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try{
            SoundClip down=null,up=null;
            if(enabled){
                down=await Import(press,created,cancel);
                up=SameFile(press,release)?down:await Import(release,created,cancel);
            }
            cancel.ThrowIfCancellationRequested();
            File.WriteAllLines(temp,new[]{enabled?"custom":"default",down==null?"":Path.GetFileName(down.Path),down==null?"":down.Name,
                up==null?"":Path.GetFileName(up.Path),up==null?"":up.Name});
            if(File.Exists(manifest))File.Replace(temp,manifest,null);else File.Move(temp,manifest);
            created.Clear();
            var oldPress=Press;var oldRelease=Release;
            Enabled=enabled;Press=down;Release=up;
            foreach(var old in new[]{oldPress,oldRelease}){
                if(old!=null && !SameFile(old,down) && !SameFile(old,up))DeleteImported(old.Path);
            }
            CleanupOrphans();
        }finally{
            DeleteImported(temp);
            foreach(var file in created)DeleteImported(file);
        }
    }
    static bool SameFile(SoundClip first,SoundClip second){
        return first!=null && second!=null && string.Equals(first.Path,second.Path,StringComparison.OrdinalIgnoreCase);
    }
    async Task<SoundClip> Import(SoundClip clip,List<string> created,CancellationToken cancel){
        if(clip==null || SameFile(clip,Press) || SameFile(clip,Release))return clip;
        cancel.ThrowIfCancellationRequested();
        string path=Path.Combine(folder,Guid.NewGuid().ToString("N")+".wav");
        using(File.Create(path)){}
        created.Add(path);
        var source=await Finish(StorageFile.GetFileFromPathAsync(Path.GetFullPath(clip.Path)));
        var destination=await Finish(StorageFile.GetFileFromPathAsync(Path.GetFullPath(path)));
        var profile=MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
        profile.Audio=AudioEncodingProperties.CreatePcm(48000,2,16);
        var job=await Finish(new MediaTranscoder().PrepareFileTranscodeAsync(source,destination,profile));
        if(!job.CanTranscode)throw new InvalidDataException("Windows 无法解码这个音频。");
        var operation=job.TranscodeAsync();
        var completion=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed=(op,status)=>{
            try{op.GetResults();completion.TrySetResult(true);}catch(Exception e){completion.TrySetException(e);}
        };
        using(cancel.Register(operation.Cancel)){await completion.Task;}
        return new SoundClip(path,clip.Name);
    }
    static Task<T> Finish<T>(IAsyncOperation<T> operation){
        var completion=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed=(op,status)=>{
            try{completion.TrySetResult(op.GetResults());}catch(Exception e){completion.TrySetException(e);}
        };
        return completion.Task;
    }
}
