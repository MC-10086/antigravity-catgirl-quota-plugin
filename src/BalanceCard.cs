using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

internal sealed class BalanceCard : StackPanel {
    internal const double ContentWidth=166;
    internal static readonly FontFamily BubbleFont=new FontFamily("SimSun");
    internal static readonly Brush Indigo=new BrushConverter().ConvertFromString("#283870") as Brush;
    static readonly Brush BodyInk=new BrushConverter().ConvertFromString("#334268") as Brush;
    readonly Dictionary<TextBlock,DateTimeOffset> countdowns=new Dictionary<TextBlock,DateTimeOffset>();
    DateTimeOffset nextUpdate;
    BalanceCard(){
        Width=ContentWidth;
        TextElement.SetFontFamily(this,BubbleFont);
        TextElement.SetFontSize(this,13);
        TextElement.SetForeground(this,BodyInk);
    }

    internal static string Remaining(TimeSpan span){
        if(span<=TimeSpan.Zero)return "已到重置时间";
        if(span.TotalMinutes<1)return "不到 1 分钟后重置";
        var minutes=(long)Math.Ceiling(span.TotalMinutes);
        long hours=minutes/60,days=hours/24;
        string duration;
        if(days>0)duration=days+" 天"+(hours%24>0?" "+(hours%24)+" 小时":"");
        else if(hours>0)duration=hours+" 小时"+(minutes%60>0?" "+(minutes%60)+" 分钟":"");
        else duration=minutes+" 分钟";
        return duration+"后重置";
    }
    void AddReset(Panel parent,DateTimeOffset reset,TextAlignment alignment){
        double leftInset=alignment==TextAlignment.Left?13:3;
        var caption=new TextBlock{FontSize=11,Foreground=Brushes.Black,Margin=new Thickness(leftInset,0,3,0),
            TextAlignment=alignment,ToolTip=reset.ToLocalTime().ToString("yyyy-MM-dd HH:mm")};
        countdowns.Add(caption,reset);parent.Children.Add(caption);
    }
    internal void UpdateCountdowns(DateTimeOffset now){
        if(countdowns.Count==0 || now<nextUpdate)return;
        nextUpdate=now.AddSeconds(1);
        foreach(var pair in countdowns){
            var text=Remaining(pair.Value-now);
            if(pair.Key.Text!=text)pair.Key.Text=text;
        }
    }
    internal static BalanceCard ForNotice(string text){
        if(!text.StartsWith("本轮消耗\n",StringComparison.Ordinal) || !text.Contains("\n"+TurnUsage.ResetPrefix))return null;
        var card=new BalanceCard();
        foreach(var line in text.Split('\n')){
            DateTimeOffset reset;
            if(line.StartsWith(TurnUsage.ResetPrefix,StringComparison.Ordinal) && Quota.TryReset(line.Substring(TurnUsage.ResetPrefix.Length),out reset)){
                card.AddReset(card,reset,TextAlignment.Center);
            }else{
                card.Children.Add(new TextBlock{Text=line,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,
                    FontSize=line.StartsWith("会话 ",StringComparison.Ordinal)?11:13,Foreground=Indigo});
            }
        }
        card.UpdateCountdowns(DateTimeOffset.UtcNow);
        return card;
    }
    static FrameworkElement Ring(decimal fraction){
        var ring=new Grid{Width=18,Height=18,Margin=new Thickness(6,0,0,0)};
        ring.Children.Add(new Ellipse{Stroke=Brushes.Gainsboro,StrokeThickness=2.5});
        if(fraction==1)ring.Children.Add(new Ellipse{Stroke=Brushes.SeaGreen,StrokeThickness=2.5});
        else if(fraction>0){
            double angle=(double)fraction*2*Math.PI,r=7.5;
            var arc=new StreamGeometry();
            using(var c=arc.Open()){
                c.BeginFigure(new Point(9,9-r),false,false);
                c.ArcTo(new Point(9+r*Math.Sin(angle),9-r*Math.Cos(angle)),new Size(r,r),0,fraction>.5m,SweepDirection.Clockwise,true,false);
            }
            ring.Children.Add(new Path{Data=arc,Stroke=Brushes.SeaGreen,StrokeThickness=2.5});
        }
        return ring;
    }
    internal static BalanceCard Build(List<Quota.Group> groups){
        var list=new BalanceCard();
        foreach(var group in groups){
            list.Children.Add(new TextBlock{Text=string.IsNullOrWhiteSpace(group.Name)?"套餐额度":group.Name,FontWeight=FontWeights.Bold,FontSize=14,
                Foreground=Indigo,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,2,0,1)});
            var rows=new StackPanel();
            foreach(var item in group.Entries.Select(e=>new {Entry=e, Cycle=Quota.PeriodOf(e.Window,e.Label,e.Id)}).OrderBy(x=>x.Cycle)){
                var entry=item.Entry;
                var row=new DockPanel{Margin=new Thickness(3,1,3,0)};
                if(entry.Fraction.HasValue){
                    var ring=Ring(entry.Fraction.Value);DockPanel.SetDock(ring,Dock.Right);row.Children.Add(ring);
                }
                var value=new TextBlock{Text=entry.Value,FontSize=15,FontWeight=FontWeights.Bold,Foreground=Indigo,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,0,0)};
                DockPanel.SetDock(value,Dock.Right);row.Children.Add(value);
                string label=item.Cycle==Quota.Period.FiveHours?"五小时剩余":item.Cycle==Quota.Period.Weekly?"每周剩余":entry.Label;
                row.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
                rows.Children.Add(row);
                DateTimeOffset reset;
                if(Quota.TryReset(entry.RawReset,out reset))list.AddReset(rows,reset,TextAlignment.Left);
            }
            list.Children.Add(rows);
        }
        list.UpdateCountdowns(DateTimeOffset.UtcNow);
        return list;
    }
}
