using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Qiye
{
    internal sealed partial class Desk
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string x, string y);
        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(ref Guid rfid, uint flags, IntPtr token, out IntPtr path);

        private static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        private TreeView folders;
        private ColumnDefinition sideWidth;
        private TreeViewItem computer;
        private bool showSidebar = true;
        private int savedWidth = 236;
        private int navigationVersion;
        private int treeVersion;
        private string sidebarFile;

        private sealed class Branch : TreeViewItem
        {
            internal string Location;
            internal Task Loading;
        }

        private void SetupSidebar()
        {
            folders = Get<TreeView>("Folders");
            sideWidth = Get<ColumnDefinition>("SideWidth");
            sidebarFile = Path.Combine(Library.Profile, "sidebar.txt");
            try
            {
                if (File.Exists(sidebarFile))
                {
                    var lines = File.ReadAllLines(sidebarFile);
                    int width;
                    if (lines.Length >= 2 && Int32.TryParse(lines[1], out width))
                    {
                        showSidebar = lines[0] != "hidden";
                        savedWidth = Math.Max(155, Math.Min(440, width));
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            Click("TreeSwitch", ToggleSidebar);
            Click("TreeReload", ReloadFolders);
            Click("Locate", FollowFolder);
            Get<GridSplitter>("SideSplit").DragCompleted += delegate {
                savedWidth = (int)Math.Round(sideWidth.ActualWidth);
                SaveSidebar();
            };
            Get<Grid>("Home").SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                Get<Border>("SearchBorder").Width = Math.Max(180, Math.Min(340,e.NewSize.Width-380));
            };
            Get<Grid>("Workspace").SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                sideWidth.MaxWidth = Math.Min(440, Math.Max(155,e.NewSize.Width-520));
            };
            folders.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                var node = folders.SelectedItem as Branch;
                if (e.Key == Key.Enter && node != null)
                {
                    e.Handled = true;
                    GoTo(node, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                }
                else if (e.Key == Key.F5)
                {
                    e.Handled = true;
                    ReloadFolders();
                }
            };
            DisplaySidebar();
        }

        private void SaveSidebar()
        {
            try { File.WriteAllLines(sidebarFile, new[] {showSidebar ? "visible" : "hidden",savedWidth.ToString()}); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void ToggleSidebar()
        {
            showSidebar = !showSidebar;
            DisplaySidebar();
            SaveSidebar();
        }

        private void DisplaySidebar()
        {
            var toggle = Get<Button>("TreeSwitch");
            toggle.Background = showSidebar ? Pale : Brushes.Transparent;
            toggle.Foreground = showSidebar ? Teal : InkSoft;
            toggle.ToolTip = showSidebar ? I18n.T("top.treeHideTip") : I18n.T("top.treeShowTip");
            Show("Sidebar", showSidebar);
            Show("SideSplit", showSidebar);
            sideWidth.MinWidth = showSidebar ? 155 : 0;
            sideWidth.Width = new GridLength(showSidebar ? savedWidth : 0);
            Get<Grid>("MainStage").Margin = showSidebar ? new Thickness(0,0,10,10) : new Thickness(10,0,10,10);
            if (showSidebar && computer == null) ReloadFolders();
            else FollowFolder();
        }

        private TreeViewItem Section(string caption)
        {
            var header = Label(caption,13,Ink);
            header.FontWeight = FontWeights.SemiBold;
            var group = new TreeViewItem { Header=header, Style=(Style)Window.Resources["Branch"] };
            folders.Items.Add(group);
            group.IsExpanded = true;
            return group;
        }

        private void ReloadFolders()
        {
            treeVersion++;
            navigationVersion++;
            folders.Items.Clear();
            var shortcuts = Section(I18n.T("side.quickAccess"));
            AddPlace(shortcuts,I18n.T("side.desktop"),Environment.SpecialFolder.DesktopDirectory,"\uE7F4");
            AddPlace(shortcuts,I18n.T("side.documents"),Environment.SpecialFolder.MyDocuments,"\uE8A5");
            AddPlace(shortcuts,I18n.T("side.pictures"),Environment.SpecialFolder.MyPictures,"\uEB9F");
            var downloads = GetDownloadsPath();
            if (!String.IsNullOrWhiteSpace(downloads) && (downloads.StartsWith(@"\\") || Directory.Exists(downloads)))
                shortcuts.Items.Add(Node(I18n.T("side.downloads"), downloads, "\uE896"));

            computer = Section(I18n.T("side.thisPc"));
            int version = treeVersion;
            foreach (string root in Environment.GetLogicalDrives())
            {
                var driveNode = Node(root, root, "\uEDA2");
                computer.Items.Add(driveNode);
                LoadDriveLabel(driveNode, root, version);
            }
            FollowFolder();
        }

        private static string GetDownloadsPath()
        {
            var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr ptr;
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out ptr) == 0 && ptr != IntPtr.Zero)
            {
                try
                {
                    var known = Marshal.PtrToStringUni(ptr);
                    if (!String.IsNullOrWhiteSpace(known)) return known;
                }
                finally { Marshal.FreeCoTaskMem(ptr); }
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        private void LoadDriveLabel(Branch node, string root, int version)
        {
            Task.Run(delegate {
                try
                {
                    var info = new DriveInfo(root);
                    if (!info.IsReady) return;
                    string label = info.VolumeLabel;
                    string letter = root.TrimEnd('\\');
                    string caption = String.IsNullOrWhiteSpace(label) ? letter : label + " (" + letter + ")";
                    Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                        if (version != treeVersion || isClosed) return;
                        var row = node.Header as DockPanel;
                        if (row != null && row.Children.Count > 1)
                        {
                            var text = row.Children[1] as TextBlock;
                            if (text != null) text.Text = caption;
                        }
                    }));
                }
                catch { }
            });
        }

        private void AddPlace(TreeViewItem group,string label,Environment.SpecialFolder special,string icon)
        {
            string path = Environment.GetFolderPath(special, Environment.SpecialFolderOption.DoNotVerify);
            if (!String.IsNullOrWhiteSpace(path)) group.Items.Add(Node(label,path,icon));
        }

        private Branch Node(string caption,string path,string symbol)
        {
            var row = new DockPanel { Background=Brushes.Transparent,Cursor=Cursors.Hand,ToolTip=path };
            FrameworkElement icon;
            if (symbol==null)
            {
                var front = darkTheme ? ColorOf("#60A5FA") : ColorOf("#3B82F6");
                var back = darkTheme ? ColorOf("#3B66A8") : ColorOf("#93C5FD");
                icon = (FrameworkElement)FolderVector(15, front, back);
            }
            else icon = new TextBlock { Text=symbol, Width=17, FontSize=14.5, Foreground=Teal,
                FontFamily=IconFont,VerticalAlignment=VerticalAlignment.Center };
            icon.Margin = new Thickness(0,0,8,0);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock { Text=caption, VerticalAlignment=VerticalAlignment.Center,
                                              Margin=new Thickness(0,0,12,0) });
            var node = new Branch { Location=path, Header=row, Style=(Style)Window.Resources["Branch"] };
            // The placeholder gives each unopened folder an expander without querying every child.
            node.Items.Add(Label(I18n.T("side.loading"),12,Muted));
            node.Expanded += async delegate(object sender, RoutedEventArgs e) {
                if (e.OriginalSource==node) await EnsureChildren(node);
            };
            row.MouseDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ChangedButton!=MouseButton.Left && e.ChangedButton!=MouseButton.Middle) return;
                e.Handled = true;
                if (e.ClickCount==2) { node.IsExpanded=!node.IsExpanded; return; }
                node.Focus();
                node.IsSelected = true;
                GoTo(node, e.ChangedButton==MouseButton.Middle || Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            };
            row.ContextMenu = Menu();
            row.ContextMenuOpening += delegate {
                var menu = Menu();
                MenuItem(menu,I18n.T("menu.openInNewTab"),delegate { GoTo(node,true); });
                MenuItem(menu,Library.Find(path)==null ? I18n.T("menu.addFavorite") : I18n.T("menu.editFavorite"),
                    delegate { Guard(delegate { Edit(Library.Find(path),path); }); });
                MenuItem(menu,I18n.T("menu.copyPath"),delegate { Guard(delegate { CopyPath(path); }); });
                MenuItem(menu,I18n.T("menu.openExternal"),delegate { Guard(delegate { OpenExternal(path); }); });
                MenuItem(menu,I18n.T("menu.openTerminal"),delegate { Guard(delegate { OpenTerminal(path); }); });
                row.ContextMenu = menu;
            };
            return node;
        }

        private async void GoTo(Branch node, bool newPage)
        {
            int version = ++navigationVersion;
            string path = node.Location;
            bool exists = await Task.Run(()=>Directory.Exists(path));
            if (version!=navigationVersion || isClosed) return;
            if (!exists)
            {
                MessageBox.Show(Window,I18n.F("dlg.folderUnreachable",path),I18n.T("app.shortName"));
                FollowFolder();
                return;
            }
            Guard(delegate {
                if (newPage || Active==null) Select(Insert(path, Pages.Count));
                else if (Active.IsBlank) FillBlankTab(Active, path);
                else if (!Library.Same(Active.Current,path)) Active.Navigate(path);
            });
        }

        internal async void RefreshTreeNode(string folderPath)
        {
            if (!showSidebar || Compact || computer == null || String.IsNullOrEmpty(folderPath)) return;
            var matches = new List<Branch>();
            FindLoadedBranches(folders, folderPath, matches);
            foreach (var branch in matches)
            {
                if (branch.Loading == null && !branch.IsExpanded) continue;
                branch.Loading = null;
                await EnsureChildren(branch);
                if (isClosed) return;
            }
            if (Active != null && !Active.IsBlank && Library.Same(Active.Current, folderPath))
                FollowFolder();
        }

        private void FindLoadedBranches(ItemsControl container, string targetPath, List<Branch> results)
        {
            if (container == null) return;
            foreach (var item in container.Items)
            {
                var branch = item as Branch;
                if (branch != null)
                {
                    if (Library.Same(branch.Location, targetPath))
                    {
                        results.Add(branch);
                        continue;
                    }
                    if (branch.Loading != null && targetPath.StartsWith(branch.Location.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                        FindLoadedBranches(branch, targetPath, results);
                }
                else
                {
                    var group = item as TreeViewItem;
                    if (group != null) FindLoadedBranches(group, targetPath, results);
                }
            }
        }

        private Task EnsureChildren(Branch node)
        {
            if (node.Loading==null) node.Loading=LoadChildren(node);
            return node.Loading;
        }

        private async Task LoadChildren(Branch node)
        {
            int version=treeVersion;
            try
            {
                string path=node.Location;
                var children=await Task.Run(delegate {
                    var list=new List<DirectoryInfo>();
                    foreach (var dir in new DirectoryInfo(path).EnumerateDirectories())
                    {
                        try
                        {
                            if ((dir.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        }
                        catch { continue; }
                        list.Add(dir);
                    }
                    var result=list.ToArray();
                    Array.Sort(result,delegate(DirectoryInfo a,DirectoryInfo b) {
                        return StrCmpLogicalW(a.Name,b.Name);
                    });
                    return result;
                });
                if (version!=treeVersion || isClosed) return;
                node.Items.Clear();
                for (int i=0;i<children.Length;i++)
                {
                    if (i>0 && i%100==0)
                    {
                        await Dispatcher.Yield(DispatcherPriority.Background);
                        if (version!=treeVersion || isClosed) return;
                    }
                    var child=children[i];
                    node.Items.Add(Node(child.Name,child.FullName,null));
                }
            }
            catch (Exception ex)
            {
                node.Items.Clear();
                var notice=Label(I18n.T("side.readError"),12,Muted);
                notice.ToolTip=ex.Message;
                node.Items.Add(notice);
            }
        }

        // Ignore slow completions from a previous tab or a hidden/refreshed tree.
        private async void FollowFolder()
        {
            int version=++navigationVersion;
            Get<Button>("Locate").IsEnabled=Active!=null && !Active.IsBlank;
            if (!showSidebar || Compact || computer==null) return;
            if (Active==null || Active.IsBlank)
            {
                var selected=folders.SelectedItem as Branch;
                if (selected!=null) selected.IsSelected=false;
                return;
            }
            string target=Active.Current;
            string root=Path.GetPathRoot(target);
            if (String.IsNullOrEmpty(root)) return;
            computer.IsExpanded=true;
            Branch current=computer.Items.OfType<Branch>().FirstOrDefault(x=>Library.Same(x.Location,root));
            if (current==null)
            {
                current=Node(root,root,"\uE968");
                computer.Items.Add(current);
            }
            foreach (string part in target.Substring(root.Length).Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries))
            {
                current.IsExpanded=true;
                await EnsureChildren(current);
                if (version!=navigationVersion || isClosed) return;
                string path=Path.Combine(current.Location,part);
                var next=current.Items.OfType<Branch>().FirstOrDefault(x=>Library.Same(x.Location,path));
                if (next==null)
                {
                    // An accessible descendant may be new, or its parent may not be listable.
                    next=Node(part,path,null);
                    current.Items.Add(next);
                }
                current=next;
            }
            current.IsSelected=true;
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (version==navigationVersion && !isClosed)
                Reveal((FrameworkElement)current.Header);
        }

        private static void Reveal(FrameworkElement header)
        {
            // A stretched header can be as wide as the longest item in any expanded branch.
            // Position its leading icon and label, keeping the nearby expanders in view.
            DependencyObject parent=VisualTreeHelper.GetParent(header);
            while (parent!=null && !(parent is ScrollViewer))
                parent=VisualTreeHelper.GetParent(parent);
            var scroll=parent as ScrollViewer;
            if (scroll==null) return;
            var point=header.TranslatePoint(new Point(),scroll);
            double indent=point.X+scroll.HorizontalOffset;
            scroll.ScrollToHorizontalOffset(Math.Max(0,indent-Math.Max(35,scroll.ViewportWidth-125)));
            if (point.Y<3 || point.Y+header.ActualHeight>scroll.ViewportHeight-3)
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset+point.Y-scroll.ViewportHeight*0.55);
        }
    }
}
