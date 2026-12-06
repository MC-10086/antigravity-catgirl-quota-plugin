using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal static class SoundAudit {
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Save(CustomSounds settings,bool enabled,SoundClip down,SoundClip up){
        Task.Run(()=>settings.SaveAsync(enabled,down,up,CancellationToken.None)).GetAwaiter().GetResult();
    }
    internal static void Run(){
        string folder=Path.Combine(Path.GetTempPath(),"qb-sound-audit-"+Guid.NewGuid().ToString("N"));
        var assets=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets"));
        try{
            Directory.CreateDirectory(folder);
            string source=Path.Combine(folder,"自定义.wav");
            File.Copy(Path.Combine(assets,@"sounds\press.wav"),source);
            var original=new SoundClip(source,Path.GetFileName(source));
            var settings=new CustomSounds(Path.Combine(folder,"sounds"));
            Save(settings,true,original,original);
            var down=settings.Press;var up=settings.Release;
            Check(down.Path==up.Path && File.Exists(down.Path),"Two slots using the same source share one imported WAV");
            using(var output=new GestureOutput()){
                var samples=(byte[])typeof(GestureOutput).GetMethod("ReadClip",BindingFlags.NonPublic|BindingFlags.Instance)
                    .Invoke(output,new object[]{down.Path});
                Check(samples!=null && samples.Length>0 && samples.Length%4==0,"Imported PCM must use the fast sound path");
            }
            try{Save(settings,true,original,new SoundClip(Path.Combine(folder,"missing.mp3"),"missing.mp3"));throw new InvalidOperationException("Invalid file was accepted");}
            catch(FileNotFoundException){}
            Check(Directory.GetFiles(Path.Combine(folder,"sounds"),"*.wav").Length==1 && settings.Press==down,"Failed two-file import must roll back");
            File.Delete(source);
            var played=new List<string>();
            var media=new MascotMedia(assets,new Image());
            var pointer=new PointerSounds(media,(p,f)=>{if(settings.Enabled)Check(f==null,"Empty slot cannot fall back");played.Add(p);},settings);
            pointer.Down(100);Check(played.SequenceEqual(new[]{down.Path}),"Press must play immediately on a tap");
            pointer.Up(101,false);
            Check(played.SequenceEqual(new[]{down.Path,up.Path}),"Short tap must play press then release");
            Save(settings,true,null,up);played.Clear();
            Check(File.Exists(up.Path),"Clearing one slot must retain the other slot's file");
            pointer.Down(200);pointer.StartHold();Check(played.Count==0,"Empty press must be silent");
            pointer.Up(600,true);Check(played.SequenceEqual(new[]{up.Path}),"Release-only works on drag");
            Save(settings,true,up,null);played.Clear();
            pointer.Down(700);pointer.Up(710,false);
            Check(played.Count==1 && File.Exists(settings.Press.Path),"Press-only works after moving the source file");
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
            using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"},Path.Combine(folder,"appearance.txt"))){
                var current=(CustomSounds)typeof(Widget).GetField("customSounds",flags).GetValue(widget);
                current.Load();
                Check(current.Enabled && current.Press.Name==original.Name && current.Release==null,"Saved choices must reload");
                var cat=(Button)((Canvas)widget.Child).Children[0];
                var settingsItem=cat.ContextMenu.Items.OfType<MenuItem>().Single(m=>Equals(m.Header,"设置中心…"));
                Action open=()=>{
                    settingsItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    var sw=(SettingsWindow)typeof(Widget).GetField("settingsWindow",flags).GetValue(widget);
                    sw.SelectTab(3);
                    typeof(Widget).GetMethod("OpenSoundEditor",flags).Invoke(widget,null);
                    sw.Close();
                };
                Func<StackPanel> panel=()=> (StackPanel)((SoundEditor)typeof(Widget).GetField("soundEditor",flags).GetValue(widget)).Content;
                open();
                var rows=panel().Children.OfType<Border>().ToArray();
                var select=(DockPanel)((StackPanel)rows[0].Child).Children[1];
                var clear=select.Children.OfType<Button>().First(b=>Equals(b.Content,"清空"));
                clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Action<string> action=label=>panel().Children.OfType<DockPanel>().Single().Children.OfType<Button>().Single(b=>Equals(b.Content,label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                action("保存自定义");settings.Load();played.Clear();
                pointer.Down(800);pointer.Up(810,false);
                Check(settings.Enabled && played.Count==0,"Save two empty slots for full silence");
                open();action("恢复默认");settings.Load();
                pointer.Down(900);pointer.Up(910,false);
                Check(!settings.Enabled && played.Count==1 && Path.GetFileName(played[0])=="tap.wav","Restore bundled tap audio");
                string orphanGuid=Path.Combine(folder,"sounds",Guid.NewGuid().ToString("N")+".wav");
                string keepUser=Path.Combine(folder,"sounds","keep-me.wav");
                File.WriteAllBytes(orphanGuid,new byte[]{1,2,3,4});
                File.WriteAllBytes(keepUser,new byte[]{1,2,3,4});
                settings.Load();
                Check(!File.Exists(orphanGuid) && File.Exists(keepUser),"Load cleans orphaned imported GUID WAVs while preserving unrelated files");
                // Transient lock on settings.txt must never trigger CleanupOrphans and wipe valid imported WAVs.
                string guardedGuid=Path.Combine(folder,"sounds",Guid.NewGuid().ToString("N")+".wav");
                File.WriteAllBytes(guardedGuid,new byte[]{1,2,3,4});
                string manifestPath=Path.Combine(folder,"sounds","settings.txt");
                using(var locked=new FileStream(manifestPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                    var fresh=new CustomSounds(Path.Combine(folder,"sounds"));
                    fresh.Load();
                }
                Check(File.Exists(guardedGuid),"transient IOException reading settings.txt must not delete imported WAVs");
            }
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
}
