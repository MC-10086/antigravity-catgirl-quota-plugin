using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

internal sealed class QuoteEditor : EditorWindow {
    readonly QuoteBook book;
    readonly ListBox list=new ListBox();
    readonly TextBox input=new TextBox{MinHeight=28,VerticalContentAlignment=VerticalAlignment.Center};
    readonly Button add=new Button{Content="添加",IsEnabled=false};
    readonly Button remove=new Button{Content="删除所选",IsEnabled=false};
    internal QuoteEditor(QuoteBook book,ResourceDictionary theme,bool dark):base(theme,dark){
        this.book=book;
        Title="管理自动语录";Width=420;Height=418;MinWidth=320;MinHeight=240;
        var panel=new DockPanel{Margin=new Thickness(16)};
        var edit=new DockPanel{Margin=new Thickness(0,12,0,0)};
        if(!SystemParameters.HighContrast){
            list.Style=(Style)theme["QuoteList"];list.ItemContainerStyle=(Style)theme["QuoteRow"];
            input.Style=(Style)theme["QuoteInput"];
            add.Style=(Style)theme["QuoteAdd"];remove.Style=(Style)theme["QuoteButton"];
            remove.SetResourceReference(ForegroundProperty,"MenuCloseInk");
        }
        foreach(var button in new[]{remove,add}){
            button.Padding=new Thickness(12,5,12,5);
            button.Margin=new Thickness(6,0,0,0);
            DockPanel.SetDock(button,Dock.Right);edit.Children.Add(button);
        }
        AutomationProperties.SetName(input,"新语录");
        AutomationProperties.SetName(list,"自动语录列表");
        edit.Children.Add(input);
        DockPanel.SetDock(edit,Dock.Bottom);panel.Children.Add(edit);panel.Children.Add(list);
        Content=panel;list.ItemsSource=book.Lines;
        input.TextChanged+=(s,e)=>add.IsEnabled=!string.IsNullOrWhiteSpace(input.Text);
        list.SelectionChanged+=(s,e)=>remove.IsEnabled=list.SelectedIndex>=0;
        add.Click+=(s,e)=>AddLine();
        input.KeyDown+=(s,e)=>{if(e.Key==Key.Enter && add.IsEnabled){e.Handled=true;AddLine();}};
        remove.Click+=(s,e)=>{
            int index=list.SelectedIndex;
            if(index<0)return;
            var updated=book.Lines.ToList();updated.RemoveAt(index);
            if(Save(updated.ToArray()) && updated.Count>0)list.SelectedIndex=Math.Min(index,updated.Count-1);
        };
    }
    void AddLine(){
        string line=input.Text.Replace('\r',' ').Replace('\n',' ').Trim();
        if(line.Length==0)return;
        if(Save(book.Lines.Concat(new[]{line}).ToArray())){
            input.Clear();list.SelectedIndex=list.Items.Count-1;
            list.ScrollIntoView(list.SelectedItem);input.Focus();
        }
    }
    bool Save(string[] updated){
        try{book.Save(updated);list.ItemsSource=book.Lines;return true;}
        catch(IOException){}catch(UnauthorizedAccessException){}
        MessageBox.Show(this,"语录未能保存，请检查本地文件是否可写后重试。",Title,MessageBoxButton.OK,MessageBoxImage.Warning);
        return false;
    }
}
