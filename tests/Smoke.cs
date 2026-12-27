using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Qiye
{
    internal static class Smoke
    {
        [DllImport("ole32.dll")] private static extern int OleInitialize(IntPtr reserved);
        [DllImport("ole32.dll")] private static extern void OleUninitialize();
        private static Desk desk;
        private static string sample;
        private static int result=1;

        private static void Expect(bool value, string name)
        {
            if (!value) throw new InvalidOperationException("Failed: " + name);
            Console.WriteLine("OK  " + name);
        }

        private static async Task Until(Func<bool> ready, string name)
        {
            for (int i=0; i<150 && !ready(); i++) await Task.Delay(70);
            Expect(ready(),name);
        }

        private static string PathOf(TreeViewItem item)
        {
            if (item==null) return null;
            return ((FrameworkElement)item.Header).ToolTip as string;
        }

        private static TreeViewItem Selected()
        {
            return desk.Get<TreeView>("Folders").SelectedItem as TreeViewItem;
        }

        private static void Click(string name)
        {
            desk.Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        private static void ClickFolder(TreeViewItem item,MouseButton button)
        {
            var e=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,button);
            e.RoutedEvent=Mouse.MouseDownEvent;
            ((FrameworkElement)item.Header).RaiseEvent(e);
        }

        private static async Task Run()
        {
            var lib=desk.Library;
            Expect(lib.Items.Count==0,"empty initial profile");
            var a=Directory.CreateDirectory(Path.Combine(sample,"Examples","Alpha")).FullName;
            var b=Directory.CreateDirectory(Path.Combine(a,"Beta")).FullName;
            var c=Directory.CreateDirectory(Path.Combine(b,"Gamma")).FullName;
            var items=new[] {a,b,c}.Select(p=>new Favorite {name=Library.ShortName(p),path=p}).ToList();
            lib.Commit(items);
            desk.Move(items[0],2);
            Expect(new Library(lib.Profile).Items[2].path==a,"favorites persist in order");
            Expect(desk.Get<TreeView>("Folders").Items.Count>=2,"sidebar roots");
            var width=desk.Get<ColumnDefinition>("SideWidth");
            width.Width=new GridLength(255);
            desk.Window.UpdateLayout();
            desk.Get<GridSplitter>("SideSplit").RaiseEvent(new DragCompletedEventArgs(31,0,false)
                { RoutedEvent=Thumb.DragCompletedEvent });
            Expect(File.ReadAllLines(Path.Combine(lib.Profile,"sidebar.txt"))[1]=="255","remember width");
            desk.Open(a);
            await Until(()=>desk.Active.Ready && PathOf(Selected())==a,"native tab and selected path");
            var first=Selected();
            first.IsExpanded=true;
            await Until(()=>first.Items.OfType<TreeViewItem>().Any(x=>PathOf(x)==b),"expand folder");
            var child=first.Items.OfType<TreeViewItem>().Single(x=>PathOf(x)==b);
            ClickFolder(child,MouseButton.Left);
            await Until(()=>desk.Pages.Count==1 && desk.Active.Current==b && PathOf(Selected())==b,"navigate in place");
            Click("Back");
            await Until(()=>desk.Active.Current==a && PathOf(Selected())==a,"history sync");
            ClickFolder(child,MouseButton.Middle);
            await Until(()=>desk.Pages.Count==2 && desk.Active.Ready && desk.Active.Current==b,"open child in second tab");
            desk.Open(c);
            await Until(()=>desk.Active.Ready && PathOf(Selected())==c,"expand ancestors on tab open");
            desk.Select(desk.Pages[0]);
            desk.Select(desk.Pages[1]);
            await Until(()=>PathOf(Selected())==b,"switch tabs");
            Click("TreeSwitch");
            desk.Window.UpdateLayout();
            Expect(desk.Get<ColumnDefinition>("SideWidth").ActualWidth==0 &&
                   desk.Get<Border>("Sidebar").Visibility==Visibility.Collapsed,"hide and reclaim space");
            desk.Select(desk.Pages[2]);
            Click("TreeSwitch");
            await Until(()=>PathOf(Selected())==c,"restore and follow active tab");
            Expect(width.Width.Value==255,"width survives hiding");
            var current=Selected();
            current.IsExpanded=true;
            await Until(()=>current.Items.Count==0,"empty leaf");
            var newChild=Directory.CreateDirectory(Path.Combine(c,"New child")).FullName;
            Click("TreeReload");
            await Until(()=>PathOf(Selected())==c && Selected()!=current,"refresh active path");
            var reloaded=Selected();
            reloaded.IsExpanded=true;
            await Until(()=>reloaded.Items.OfType<TreeViewItem>().Any(x=>PathOf(x)==newChild),"refresh new subfolder");
            desk.ToggleCompact();
            Expect(!desk.Get<Grid>("Workspace").IsVisible,"compact strip");
            desk.ToggleCompact();
            await Until(()=>PathOf(Selected())==c,"return to browser");
            foreach (var page in desk.Pages.ToArray()) desk.ClosePage(page);
            Expect(desk.Active==null && desk.Get<Grid>("Home").IsVisible,"close to favorites");
            Click("TreeSwitch");
            Expect(File.ReadAllLines(Path.Combine(lib.Profile,"sidebar.txt"))[0]=="hidden","remember visibility");
        }

        [STAThread]
        private static int Main()
        {
            OleInitialize(IntPtr.Zero);
            try
            {
                sample=Path.Combine(Path.GetTempPath(),"Qiye-test-"+Guid.NewGuid().ToString("N"));
                var app=new Application();
                desk=new Desk(new Library(Path.Combine(sample,"Profile")));
                desk.Window.ShowActivated=false;
                desk.Window.ShowInTaskbar=false;
                desk.Window.WindowStartupLocation=WindowStartupLocation.Manual;
                desk.Window.Left=-5000;
                desk.Window.Top=40;
                desk.Window.ContentRendered+=Start;
                app.Run(desk.Window);
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally
            {
                OleUninitialize();
                if (sample!=null && Directory.Exists(sample))
                {
                    var temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                    var folder=new DirectoryInfo(sample);
                    if (folder.Parent.FullName.TrimEnd('\\')==temp && folder.Name.StartsWith("Qiye-test-"))
                        folder.Delete(true);
                }
            }
            return result;
        }

        private static async void Start(object sender,EventArgs e)
        {
            desk.Window.ContentRendered-=Start;
            try { await Run(); result=0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { desk.Window.Close(); }
        }
    }
}
