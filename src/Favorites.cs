using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Qiye
{
    internal sealed partial class Desk
    {
        private const string DragKey = "QiyeFolder";
        private Point dragPoint;
        private Favorite dragCandidate;

        private void RenderFavorites()
        {
            RenderCards();
            strip.Children.Clear();
            foreach (var f in Library.Items)
            {
                var line = new StackPanel { Orientation=Orientation.Horizontal };
                line.Children.Add(new Image { Source=folder, Width=16,Height=16,Margin=new Thickness(0,0,4,0) });
                var label = Label(f.name,12,Ink);
                label.MaxWidth=150;
                line.Children.Add(label);
                var b = Make("Quiet",line, delegate { Use(f); },f.name+"\n"+f.path);
                b.Padding=new Thickness(4,4,4,4);
                b.Height=30;
                BindDrag(b,f);
                strip.Children.Add(b);
            }
            var add=Make("Glyph","\uE710",delegate { Edit(null,null); },"添加收藏");
            add.Width=31;
            add.Height=30;
            strip.Children.Add(add);
            UpdateAddress();
            RenderTabs();
        }

        private void Use(Favorite f)
        {
            if (!Directory.Exists(f.path))
            {
                if (MessageBox.Show(Window,"暂时无法访问以下文件夹，是否修改收藏路径？\n\n"+f.path,
                    f.name,MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes) Edit(f,null);
                return;
            }
            if (Compact || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) OpenExternal(f.path);
            else Open(f.path);
        }
        private void SizeCards()
        {
            double width = cards.ActualWidth;
            if (width <= 0) return;
            int columns = width < 480 ? 1 : width < 780 ? 2 : width < 1340 ? 3 : 4;
            cards.ItemWidth = Math.Floor(width/columns);
        }
        private void RenderCards()
        {
            cards.Children.Clear();
            string[] keywords = search.Text.Split(new[] {' '},StringSplitOptions.RemoveEmptyEntries);
            foreach (var f in Library.Items)
            {
                string full = f.name+" "+f.path;
                if (keywords.Any(term=>full.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)) continue;
                var panel = new DockPanel { Margin=new Thickness(15,0,37,0), LastChildFill=true };
                var icon = new Image {Source=folder,Width=37,Height=37,Margin=new Thickness(0,0,13,0)};
                DockPanel.SetDock(icon,Dock.Left);
                panel.Children.Add(icon);
                var text = new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                var title=Label(f.name,15,Ink);
                title.FontWeight=FontWeights.SemiBold;
                text.Children.Add(title);
                var line=Label(f.path,12,Muted);
                line.Margin=new Thickness(0,4,0,0);
                text.Children.Add(line);
                panel.Children.Add(text);
                var b = Make("Card",panel,delegate { Use(f); },f.name+"\n"+f.path);
                BindDrag(b,f);
                var cell=new Grid {Tag=f,Height=74,Margin=new Thickness(6,6,6,6)};
                cell.Children.Add(b);
                var more=new Button {Style=(Style)Window.Resources["Glyph"],Content="\uE712",
                    Width=25,Height=28,Foreground=Muted,Margin=new Thickness(0,0,9,0),
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,
                    ToolTip="管理收藏", IsTabStop=false};
                more.Click+=delegate { Popup(more,Actions(f)); };
                cell.Children.Add(more);
                cards.Children.Add(cell);
            }
            int count=cards.Children.Count;
            Get<TextBlock>("Count").Text = keywords.Length==0 ? count.ToString() : count+" / "+Library.Items.Count;
            Get<TextBlock>("Empty").Text=keywords.Length==0 ? "拖入文件夹，或点击“添加收藏”" : "没有匹配的收藏，试试其他名称或路径";
            Show("Empty",count==0);
            SizeCards();
        }

        private ContextMenu Actions(Favorite f)
        {
            var menu=Menu();
            MenuItem(menu,"在栖页中打开",delegate { Guard(delegate {
                if (Compact) ToggleCompact();
                Open(f.path);
            }); });
            MenuItem(menu,"在资源管理器中打开",delegate { Guard(delegate { OpenExternal(f.path); }); });
            MenuItem(menu,"在此处打开终端",delegate { Guard(delegate { OpenTerminal(f.path); }); });
            MenuItem(menu,"复制路径",delegate { Guard(delegate { CopyPath(f.path); }); });
            menu.Items.Add(new Separator());
            MenuItem(menu,"编辑名称和路径…",delegate { Guard(delegate { Edit(f,null); }); });
            if (Library.Items.IndexOf(f)>0)
                MenuItem(menu,"移到最前",delegate { Guard(delegate { Move(f,0); }); });
            MenuItem(menu,"移除收藏…",delegate { Guard(delegate { Remove(f); }); });
            return menu;
        }
        private void BindDrag(Button b, Favorite f)
        {
            b.Tag=f;
            b.ContextMenu=Menu();
            b.ContextMenuOpening+=delegate { b.ContextMenu=Actions(f); };
            b.PreviewMouseDown+=delegate(object s,MouseButtonEventArgs e) {
                if (e.ChangedButton!=MouseButton.Middle) return;
                e.Handled=true;
                Guard(delegate {
                    if (!Directory.Exists(f.path)) { Use(f); return; }
                    if (Compact) OpenExternal(f.path);
                    else Select(Insert(f.path, Pages.Count));
                });
            };
            b.PreviewMouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) {
                dragCandidate=f;
                dragPoint=e.GetPosition(Window);
            };
            b.PreviewMouseLeftButtonUp+=delegate { dragCandidate=null; };
            b.PreviewMouseMove+=delegate(object s,MouseEventArgs e) {
                if (dragCandidate!=f || e.LeftButton!=MouseButtonState.Pressed || !b.IsMouseCaptured) return;
                var distance=e.GetPosition(Window)-dragPoint;
                if (Math.Abs(distance.X)<SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(distance.Y)<SystemParameters.MinimumVerticalDragDistance) return;
                dragCandidate=null;
                b.ReleaseMouseCapture();
                DragDrop.DoDragDrop(b,new DataObject(DragKey,Library.Items.IndexOf(f)),DragDropEffects.Move);
            };
            b.DragEnter+=delegate(object s,DragEventArgs e) {
                if (e.Data.GetDataPresent(DragKey)) b.Background=Pale;
            };
            b.DragLeave+=delegate { b.ClearValue(Control.BackgroundProperty); };
            b.Drop+=delegate(object s,DragEventArgs e) {
                b.ClearValue(Control.BackgroundProperty);
                if (!e.Data.GetDataPresent(DragKey)) return;
                int from=(int)e.Data.GetData(DragKey);
                Guard(delegate { Move(Library.Items[from],Library.Items.IndexOf(f)); });
                e.Handled=true;
            };
        }
        private void DragOver(object sender,DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DragKey)) e.Effects=DragDropEffects.Move;
            else if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects=DragDropEffects.Link;
            else e.Effects=DragDropEffects.None;
            e.Handled=true;
        }
        private void Drop(object sender,DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Handled=true;
            Guard(delegate {
                var next=Library.Items.ToList();
                foreach (string file in (string[])e.Data.GetData(DataFormats.FileDrop))
                {
                    if (!Directory.Exists(file)) continue;
                    var path=Library.Normalize(file);
                    if (!next.Any(x=>Library.Same(x.path,path))) next.Add(new Favorite {name=Library.ShortName(path),path=path});
                }
                int count=next.Count-Library.Items.Count;
                if (count>0) Apply(next,"已添加 "+count+" 个文件夹");
                else MessageBox.Show(Window,"请拖入尚未收藏的文件夹。","栖页");
            });
        }

        private void Apply(List<Favorite> next, string message)
        {
            Library.Commit(next);
            RenderFavorites();
            Status(message);
        }
        internal void Move(Favorite item,int destination)
        {
            var next=Library.Items.ToList();
            if (next.IndexOf(item)==destination || !next.Remove(item)) return;
            next.Insert(destination,item);
            Apply(next,"已保存收藏顺序");
        }
        private void Remove(Favorite item)
        {
            if (MessageBox.Show(Window,"从收藏夹移除“"+item.name+"”？\n磁盘上的文件夹和文件都会保留。",
                "移除收藏",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK) return;
            var next=Library.Items.ToList();
            next.Remove(item);
            Apply(next,"已移除收藏");
        }
        private void CurrentFavorite()
        {
            if (Active==null) { Edit(null,null); return; }
            var f=Library.Find(Active.Current);
            Edit(f,Active.Current);
        }

        private TextBox Field()
        {
            return new TextBox {Height=37,Padding=new Thickness(8,3,8,3),BorderBrush=ColorOf("#C5D4D7"),
                VerticalContentAlignment=VerticalAlignment.Center,BorderThickness=new Thickness(1),
                FontSize=14,Background=Brushes.White};
        }
        private void Edit(Favorite current,string initial)
        {
            var editor=new Window {Title=current==null ? "添加收藏" : "编辑收藏",Width=520,
                SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
                Owner=Window,WindowStartupLocation=Compact ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                FontFamily=Window.FontFamily,FontSize=14,Background=ColorOf("#F7F9FA"), Icon=Window.Icon };
            var stack=new StackPanel {Margin=new Thickness(24,21,24,22)};
            editor.Content=stack;
            var editPath=Field();
            var editName=Field();
            editPath.Text=current==null ? initial ?? "" : current.path;
            editName.Text=current==null ? (initial==null ? "" : Library.ShortName(initial)) : current.name;
            stack.Children.Add(Label("文件夹路径",13,Muted));
            var row=new DockPanel {Margin=new Thickness(0,7,0,17)};
            var pick=Make("Quiet","浏览…",delegate {
                using (var picker=new System.Windows.Forms.FolderBrowserDialog())
                {
                    picker.Description="选择要收藏的文件夹";
                    picker.ShowNewFolderButton=false;
                    if (Directory.Exists(editPath.Text)) picker.SelectedPath=editPath.Text;
                    if (picker.ShowDialog(new HandleOwner(editor))==System.Windows.Forms.DialogResult.OK)
                    {
                        if (String.IsNullOrWhiteSpace(editName.Text) || editName.Text==Library.ShortName(editPath.Text))
                            editName.Text=Library.ShortName(picker.SelectedPath);
                        editPath.Text=picker.SelectedPath;
                    }
                }
            },"选择文件夹");
            pick.Background=ColorOf("#E5EDEF");
            pick.Margin=new Thickness(8,0,0,0);
            pick.Width=80;
            DockPanel.SetDock(pick,Dock.Right);
            row.Children.Add(pick);
            row.Children.Add(editPath);
            stack.Children.Add(row);
            stack.Children.Add(Label("收藏名称",13,Muted));
            editName.Margin=new Thickness(0,7,0,0);
            stack.Children.Add(editName);
            var warning=Label("",12,ColorOf("#AA461D"));
            warning.Margin=new Thickness(0,8,0,8);
            warning.Height=19;
            stack.Children.Add(warning);
            var controls=new StackPanel {Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right};
            var cancel=Make("Quiet","取消",delegate { editor.DialogResult=false; },null);
            cancel.IsCancel=true;
            cancel.Width=76;
            controls.Children.Add(cancel);
            var save=Make("Primary","保存",delegate {
                try
                {
                    var path=Library.Normalize(editPath.Text);
                    if (current==null || !Library.Same(current.path,path)) CheckFolder(path);
                    var duplicate=Library.Find(path);
                    if (duplicate!=null && duplicate!=current)
                        throw new InvalidOperationException("此文件夹已收藏为“"+duplicate.name+"”。");
                    var name=String.IsNullOrWhiteSpace(editName.Text) ? Library.ShortName(path) : editName.Text.Trim();
                    var updated=new Favorite {name=name,path=path};
                    var next=Library.Items.ToList();
                    if (current==null) next.Add(updated);
                    else next[next.IndexOf(current)]=updated;
                    Apply(next, "已保存“"+name+"”");
                    search.Clear();
                    editor.DialogResult=true;
                }
                catch (Exception ex) { warning.Text=ex.Message; }
            },null);
            save.IsDefault=true;
            save.Width=90;
            save.Margin=new Thickness(9,0,0,0);
            controls.Children.Add(save);
            stack.Children.Add(controls);
            editor.Loaded+=delegate {
                var field=String.IsNullOrEmpty(editPath.Text)?editPath:editName;
                field.Focus();
                field.SelectAll();
            };
            editor.ShowDialog();
        }
        private sealed class HandleOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public HandleOwner(Window owner) { Handle=new System.Windows.Interop.WindowInteropHelper(owner).Handle; }
        }
    }
}
