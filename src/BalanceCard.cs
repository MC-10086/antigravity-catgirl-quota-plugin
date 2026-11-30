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
    internal static readonly FontFamily CardFont=new FontFamily("Microsoft YaHei UI, Segoe UI");
    internal static readonly FontFamily NumberFont=new FontFamily("Segoe UI Variable Display, Segoe UI");
    internal static readonly Brush Indigo=BrushOf("#283870");
    static readonly Brush TitleInk=BrushOf("#1E2452");
    static readonly Brush BodyInk=BrushOf("#2D3A64");
    static readonly Brush MutedInk=BrushOf("#6E7B9E");
    static readonly Brush TrackInk=BrushOf("#E4E9F4");
    static readonly Brush HighRing=BrushOf("#22A06B");
    static readonly Brush HighText=BrushOf("#1A7F54");
    static readonly Brush MidRing=BrushOf("#E59400");
    static readonly Brush MidText=BrushOf("#C87A00");
    static readonly Brush LowRing=BrushOf("#E5484D");
    static readonly Brush LowText=BrushOf("#D9383E");
    static readonly Brush LowPillBg=BrushOf("#FFE8E8");
    static readonly Brush ApprovePillBg=BrushOf("#F2EBFF");
    static readonly Brush ApproveAccent=BrushOf("#8C5BFF");
    static readonly Brush ApproveText=BrushOf("#6938DB");
    static readonly Brush UsagePillBg=BrushOf("#EBF3FF");
    static readonly Brush UsagePillBorder=BrushOf("#7AB3FF");
    static readonly Brush UsageDeltaInk=BrushOf("#1D5FD6");

    sealed class Countdown {
        internal TextBlock Block;
        internal DateTimeOffset Reset;
        internal string Prefix;
    }

    readonly List<Countdown> countdowns=new List<Countdown>();
    DateTimeOffset nextUpdate;

    static Brush BrushOf(string hex){
        var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        b.Freeze();
        return b;
    }

    BalanceCard(){
        Width=ContentWidth;
        TextElement.SetFontFamily(this,CardFont);
        TextElement.SetFontSize(this,12);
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

    static bool IsLow(decimal? fraction){return fraction.HasValue && fraction.Value<0.15m;}
    static Brush RingBrush(decimal fraction){return fraction<0.15m?LowRing:(fraction<0.40m?MidRing:HighRing);}
    static Brush ValueBrush(decimal? fraction){return !fraction.HasValue?TitleInk:(fraction.Value<0.15m?LowText:(fraction.Value<0.40m?MidText:HighText));}

    void AddReset(Panel parent,DateTimeOffset reset,TextAlignment alignment,string prefix="",bool low=false){
        double leftInset=alignment==TextAlignment.Left?6:2;
        var caption=new TextBlock{
            FontSize=11.5,
            LineHeight=13.5,
            LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
            FontWeight=low?FontWeights.SemiBold:FontWeights.Normal,
            Foreground=Brushes.Black,
            Margin=new Thickness(leftInset,0,2,1),
            TextAlignment=alignment,
            TextWrapping=TextWrapping.Wrap,
            ToolTip=reset.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
        };
        countdowns.Add(new Countdown{Block=caption,Reset=reset,Prefix=prefix??""});
        parent.Children.Add(caption);
    }

    internal void UpdateCountdowns(DateTimeOffset now){
        if(countdowns.Count==0 || now<nextUpdate)return;
        nextUpdate=now.AddSeconds(1);
        foreach(var item in countdowns){
            var text=item.Prefix+Remaining(item.Reset-now);
            if(item.Block.Text!=text)item.Block.Text=text;
        }
    }

    internal static BalanceCard BuildApproval(){
        var card=new BalanceCard();
        var badgeRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        badgeRow.Children.Add(new Ellipse{Width=6,Height=6,Fill=ApproveAccent,Margin=new Thickness(0,0,5,0),VerticalAlignment=VerticalAlignment.Center});
        badgeRow.Children.Add(new TextBlock{Text="等待确认",FontSize=10.5,FontWeight=FontWeights.Bold,Foreground=ApproveText,VerticalAlignment=VerticalAlignment.Center});
        card.Children.Add(new Border{
            Background=ApprovePillBg,BorderBrush=ApproveAccent,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(8),Padding=new Thickness(8,1.5,9,1.5),
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,4),Child=badgeRow
        });
        card.Children.Add(new TextBlock{
            Text="请求老大批准中...",FontSize=15.5,FontWeight=FontWeights.Bold,Foreground=TitleInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,3)
        });
        card.Children.Add(new TextBlock{
            Text="请在主窗口点击 Allow / Deny",FontSize=10.5,Foreground=MutedInk,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap
        });
        return card;
    }

    static Border BuildUsagePill(string label,string delta){
        var row=new DockPanel();
        var right=new TextBlock{
            Text=delta,FontFamily=NumberFont,FontSize=13.5,FontWeight=FontWeights.Bold,
            Foreground=UsageDeltaInk,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,0,0)
        };
        DockPanel.SetDock(right,Dock.Right);
        row.Children.Add(right);
        row.Children.Add(new TextBlock{
            Text=label,FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=BodyInk,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis
        });
        return new Border{
            Background=UsagePillBg,BorderBrush=UsagePillBorder,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(6),Padding=new Thickness(7,2,7,2),
            Margin=new Thickness(2,1,2,1),Child=row
        };
    }

    internal static BalanceCard ForNotice(string text){
        if(text==null || !text.StartsWith("本轮消耗\n",StringComparison.Ordinal))return null;
        var card=new BalanceCard();
        var lines=text.Split('\n');
        card.Children.Add(new TextBlock{
            Text="本轮消耗",FontSize=11,FontWeight=FontWeights.Bold,Foreground=MutedInk,
            TextAlignment=TextAlignment.Center,Margin=new Thickness(0,0,0,2)
        });
        for(int i=1;i<lines.Length;i++){
            string line=lines[i];
            int sep=line.IndexOf(" · ",StringComparison.Ordinal);
            if(sep>0 && !line.StartsWith(TurnUsage.ResetPrefix,StringComparison.Ordinal) &&
               !line.StartsWith(TurnUsage.RemainingPrefix,StringComparison.Ordinal) &&
               !line.StartsWith("会话 ",StringComparison.Ordinal)){
                string label=line.Substring(0,sep);
                string amount=line.Substring(sep+3);
                string delta=amount.StartsWith("<",StringComparison.Ordinal)||amount.StartsWith("-",StringComparison.Ordinal)?amount:"-"+amount;
                card.Children.Add(BuildUsagePill(label,delta));
                string remainingText=null;
                if(i+1<lines.Length && lines[i+1].StartsWith(TurnUsage.RemainingPrefix,StringComparison.Ordinal)){
                    remainingText=lines[++i];
                }
                DateTimeOffset reset;
                if(i+1<lines.Length && lines[i+1].StartsWith(TurnUsage.ResetPrefix,StringComparison.Ordinal) &&
                   Quota.TryReset(lines[i+1].Substring(TurnUsage.ResetPrefix.Length),out reset)){
                    i++;
                    card.AddReset(card,reset,TextAlignment.Center,remainingText!=null?remainingText+" · ":"");
                }else if(remainingText!=null){
                    card.Children.Add(new TextBlock{
                        Text=remainingText,FontSize=10,Foreground=MutedInk,
                        TextAlignment=TextAlignment.Center,Margin=new Thickness(2,0,2,2)
                    });
                }
                continue;
            }
            DateTimeOffset standaloneReset;
            if(line.StartsWith(TurnUsage.ResetPrefix,StringComparison.Ordinal) &&
               Quota.TryReset(line.Substring(TurnUsage.ResetPrefix.Length),out standaloneReset)){
                card.AddReset(card,standaloneReset,TextAlignment.Center);
            }else if(!string.IsNullOrWhiteSpace(line)){
                bool isSession=line.StartsWith("会话 ",StringComparison.Ordinal);
                card.Children.Add(new TextBlock{
                    Text=line,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,
                    FontSize=isSession?9.5:10.5,Foreground=isSession?MutedInk:BodyInk,
                    Margin=new Thickness(2,isSession?1:1.5,2,0)
                });
            }
        }
        card.UpdateCountdowns(DateTimeOffset.UtcNow);
        return card;
    }

    static FrameworkElement Ring(decimal fraction){
        var ring=new Grid{Width=17,Height=17,Margin=new Thickness(5,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        ring.Children.Add(new Ellipse{Stroke=TrackInk,StrokeThickness=2.5});
        var color=RingBrush(fraction);
        if(fraction>=1m){
            ring.Children.Add(new Ellipse{Stroke=color,StrokeThickness=2.5});
        }else if(fraction>0m){
            double angle=(double)fraction*2*Math.PI,r=7.0;
            var arc=new StreamGeometry();
            using(var c=arc.Open()){
                c.BeginFigure(new Point(8.5,8.5-r),false,false);
                c.ArcTo(new Point(8.5+r*Math.Sin(angle),8.5-r*Math.Cos(angle)),new Size(r,r),0,fraction>.5m,SweepDirection.Clockwise,true,false);
            }
            arc.Freeze();
            ring.Children.Add(new Path{
                Data=arc,Stroke=color,StrokeThickness=2.5,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
            });
        }
        return ring;
    }

    internal static BalanceCard Build(List<Quota.Group> groups){
        var list=new BalanceCard();
        foreach(var group in groups){
            list.Children.Add(new TextBlock{
                Text=string.IsNullOrWhiteSpace(group.Name)?"套餐额度":group.Name,
                FontFamily=NumberFont,FontWeight=FontWeights.Bold,FontSize=15.5,
                LineHeight=17.5,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                Foreground=TitleInk,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,
                Margin=new Thickness(0,0,0,1)
            });
            var rows=new StackPanel();
            foreach(var item in group.Entries.Select(e=>new {Entry=e, Cycle=Quota.PeriodOf(e.Window,e.Label,e.Id)}).OrderBy(x=>x.Cycle)){
                var entry=item.Entry;
                bool low=IsLow(entry.Fraction);
                var row=new DockPanel{Margin=new Thickness(2,0,2,0)};
                if(entry.Fraction.HasValue){
                    var ring=Ring(entry.Fraction.Value);
                    DockPanel.SetDock(ring,Dock.Right);
                    row.Children.Add(ring);
                }
                var valueText=new TextBlock{
                    Text=entry.Value,FontFamily=NumberFont,FontSize=low?14:15,FontWeight=FontWeights.Bold,
                    LineHeight=17,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                    Foreground=ValueBrush(entry.Fraction),VerticalAlignment=VerticalAlignment.Center
                };
                UIElement valueElement;
                if(low){
                    valueElement=new Border{
                        Background=LowPillBg,CornerRadius=new CornerRadius(4),
                        Padding=new Thickness(4,0,4,0),Margin=new Thickness(4,0,0,0),
                        VerticalAlignment=VerticalAlignment.Center,Child=valueText
                    };
                }else{
                    valueText.Margin=new Thickness(4,0,0,0);
                    valueElement=valueText;
                }
                DockPanel.SetDock(valueElement,Dock.Right);
                row.Children.Add(valueElement);
                string label=item.Cycle==Quota.Period.FiveHours?"五小时剩余":item.Cycle==Quota.Period.Weekly?"每周剩余":entry.Label;
                row.Children.Add(new TextBlock{
                    Text=label,FontSize=13.5,FontWeight=FontWeights.SemiBold,Foreground=BodyInk,
                    LineHeight=17,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                    TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center
                });
                rows.Children.Add(row);
                DateTimeOffset reset;
                if(Quota.TryReset(entry.RawReset,out reset))list.AddReset(rows,reset,TextAlignment.Left,"",low);
            }
            list.Children.Add(rows);
        }
        list.UpdateCountdowns(DateTimeOffset.UtcNow);
        return list;
    }
}
