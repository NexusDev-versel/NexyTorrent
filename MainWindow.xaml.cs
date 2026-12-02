using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using MonoTorrent;
using MonoTorrent.Client;

namespace NexyTorrent;
public partial class MainWindow : Window
{
    private string downloadFolder = GetDefaultFolder();
    private bool isDark;
    private static string SettingsFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NexyTorrent", "settings.json");
    private static string GetDefaultFolder() { try { var saved=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NexyTorrent", "settings.json"))).RootElement.GetProperty("DownloadFolder").GetString(); if (!string.IsNullOrWhiteSpace(saved)) return saved; } catch { } return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "NexyTorrent"); }
    private static void SaveFolder(string folder) { Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!); File.WriteAllText(SettingsFile, System.Text.Json.JsonSerializer.Serialize(new { DownloadFolder = folder })); }
    private static bool LoadDarkTheme() { try { return System.Text.Json.JsonDocument.Parse(File.ReadAllText(SettingsFile)).RootElement.GetProperty("DarkTheme").GetBoolean(); } catch { return false; } }
    private void SaveTheme() { Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!); File.WriteAllText(SettingsFile, System.Text.Json.JsonSerializer.Serialize(new { DownloadFolder=downloadFolder, DarkTheme=isDark })); }
    private void Theme_Click(object sender, RoutedEventArgs e) { isDark=!isDark; ApplyTheme(); SaveTheme(); }
    private void ApplyTheme()
    {
        var bg = Brush(isDark ? "#171C28" : "#F5F7FB");
        var panel = Brush(isDark ? "#232B3A" : "#FFFFFF");
        var fg = Brush(isDark ? "#E7ECF5" : "#172033");
        var muted = Brush(isDark ? "#AAB6CA" : "#7C879B");
        Background = bg; MainContent.Background = bg; ThemeButton.Content = isDark ? "☀" : "☾";
        ThemeButton.Foreground = fg; ThemeButton.Background = panel;
        foreach (var t in FindVisualChildren<TextBlock>(MainContent))
        {
            t.Foreground = fg;
            if (t == EmptyDescription || t.Text == "Управляйте файлами и скоростью загрузки" || t.Text == "Загрузка файлов зависит от доступности раздающих узлов." || t.Text == "NexyTorrent  •  v0.1") t.Foreground = muted;
            if (t.FontSize <= 11 && t.Name != "EmptyTitle") t.Foreground = muted;
        }        foreach (var tb in FindVisualChildren<TextBox>(MainContent)) { tb.Background=panel; tb.Foreground=fg; tb.BorderBrush=Brush(isDark?"#465166":"#E3E8F0"); }
        foreach (var border in FindVisualChildren<Border>(MainContent))
        {
            border.Background=panel;
            if (border.BorderBrush is SolidColorBrush) border.BorderBrush=Brush(isDark?"#3A4558":"#E8ECF3");
        }
        foreach (var button in FindVisualChildren<Button>(MainContent))
        {
            if (button == ThemeButton || button.Content?.ToString()?.Contains("Добавить торрент") == true) continue;
            button.Foreground=fg; button.Background=Brush(isDark?"#303B4E":"#EEF2F8");
        }
    }
    private static SolidColorBrush Brush(string color) => (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject d) where T:DependencyObject { for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);i++){var c=System.Windows.Media.VisualTreeHelper.GetChild(d,i);if(c is T t)yield return t;foreach(var x in FindVisualChildren<T>(c))yield return x;} }
    private readonly ClientEngine engine = new(new EngineSettingsBuilder { MaximumConnections = 300, MaximumHalfOpenConnections = 8 }.ToSettings());
    private readonly List<TorrentManager> managers = new();
    private readonly Dictionary<TorrentManager, ListBoxItem> rows = new();
    private string selectedView = "Все загрузки";
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    public MainWindow() { InitializeComponent(); isDark = LoadDarkTheme(); ApplyTheme(); FolderPath.Text = downloadFolder; timer.Tick += (_, _) => RefreshRows(); timer.Start(); Closed += async (_, _) => { timer.Stop(); await engine.StopAllAsync(); }; }

    private async void AddTorrent_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "Торрент-файлы (*.torrent)|*.torrent", CheckFileExists = true };
        if (d.ShowDialog(this) == true) { try { await PreviewTorrent(Torrent.Load(d.FileName)); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Ошибка торрента"); } return; }
        var input = new Window { Title = "Добавить magnet-ссылку", Width = 540, Height = 170, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White };
        var box = new TextBox { Margin = new Thickness(16), Height = 35, VerticalContentAlignment = VerticalAlignment.Center, Text = "magnet:?xt=urn:btih:" };
        var button = new Button { Content = "Показать файлы", Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Right };
        var panel = new DockPanel(); DockPanel.SetDock(button, Dock.Bottom); panel.Children.Add(button); panel.Children.Add(box); input.Content = panel;
        button.Click += async (_, _) => { try { var m = MagnetLink.Parse(box.Text); input.Close(); await AddMagnet(m); } catch (Exception ex) { MessageBox.Show(input, ex.Message, "Ошибка ссылки"); } };
        input.ShowDialog();
    }
    private async Task PreviewTorrent(Torrent torrent)
    {
        var tree = new TreeView { Margin = new Thickness(12), MinWidth = 460, MinHeight = 280 };
        foreach (var f in torrent.Files) tree.Items.Add(new TreeViewItem { Header = $"📄 {f.Path}   ({FormatSize(f.Length)})", IsExpanded = false });
        var start = new Button { Content = "Начать установку", Margin = new Thickness(12), Background = new SolidColorBrush(Color.FromRgb(85,118,248)), Foreground = Brushes.White };
        var panel = new DockPanel(); DockPanel.SetDock(start, Dock.Bottom); panel.Children.Add(start); panel.Children.Add(tree);
        var w = new Window { Title = $"Файлы торрента: {torrent.Name}", Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = 650, Height = 480, Content = panel, Background = Brushes.White };
        start.Click += async (_, _) => { w.Close(); await Start(torrent); }; w.ShowDialog();
    }
    private async Task AddMagnet(MagnetLink magnet)
    {
        var manager = await engine.AddAsync(magnet, downloadFolder); managers.Add(manager); AddRow(manager, magnet.Name ?? "Получение списка файлов…"); await manager.StartAsync();
    }
    private async Task Start(Torrent torrent)
    {
        try { Directory.CreateDirectory(downloadFolder); var manager = await engine.AddAsync(torrent, downloadFolder); managers.Add(manager); AddRow(manager, torrent.Name); await manager.StartAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Не удалось начать загрузку"); }
    }
    private void AddRow(TorrentManager manager, string name)
    {
        var grid = new Grid { Margin = new Thickness(14, 12, 14, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star), MinWidth = 180 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });

        var info = new StackPanel { Margin = new Thickness(0,0,12,0) };
        info.Children.Add(new TextBlock { Text=name, FontWeight=FontWeights.SemiBold, TextWrapping=TextWrapping.Wrap, MaxWidth=360, HorizontalAlignment=HorizontalAlignment.Left, TextAlignment=TextAlignment.Left });
        grid.Children.Add(info);
        Cell(grid, manager.State.ToString(), 1); Cell(grid, "—", 2); Cell(grid, "0 Б/с", 3); Cell(grid, "—", 4);
        var buttons = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center, Visibility=Visibility.Collapsed };
        var go = new Button { Content="Старт", Padding=new Thickness(9,6,9,6), Margin=new Thickness(3) }; go.Click += async (_,_) => { try { await manager.StartAsync(); } catch(Exception ex) { MessageBox.Show(this, ex.Message, "Не удалось продолжить загрузку"); } };
        var stop = new Button { Content="Стоп", Padding=new Thickness(9,6,9,6), Margin=new Thickness(3) }; stop.Click += async (_,_) => { try { await manager.StopAsync(); } catch(Exception ex) { MessageBox.Show(this, ex.Message, "Не удалось остановить загрузку"); } };
        var del = new Button { Content="Удалить", Padding=new Thickness(9,6,9,6), Margin=new Thickness(3) }; del.Click += async (_,_) => { await manager.StopAsync(); await engine.RemoveAsync(manager); managers.Remove(manager); var old=rows[manager]; rows.Remove(manager); TorrentList.Items.Remove(old); RefreshRows(); };
        buttons.Children.Add(go); buttons.Children.Add(stop); buttons.Children.Add(del); info.Children.Add(buttons);
        var item = new ListBoxItem { Content=grid, Tag=manager, Padding=new Thickness(0), HorizontalContentAlignment=HorizontalAlignment.Stretch }; item.Selected += (_,_) => { foreach (var r in rows.Values) if (r.Content is Grid rg && rg.Children.OfType<StackPanel>().LastOrDefault() is StackPanel rp) { var action=rp.Children.OfType<StackPanel>().LastOrDefault(); if(action!=null) action.Visibility=ReferenceEquals(r,item)?Visibility.Visible:Visibility.Collapsed; } }; rows[manager]=item; TorrentList.Items.Add(item); RefreshRows();
    }    private void RefreshRows()
    {
        if (TorrentList is null) return;
        foreach (var m in managers) if (rows.TryGetValue(m,out var item) && item.Content is Grid g)
        {
            var stack=g.Children.OfType<StackPanel>().First(); var name=stack.Children.OfType<TextBlock>().First();
            stack.Children.OfType<TextBlock>().Last().Text=m.State.ToString(); Set(g,1,m.State.ToString()); Set(g,2,m.Torrent is null?"—":FormatSize(m.Torrent.Size));
            var rate=m.Monitor.DownloadRate; Set(g,3,FormatSize((long)rate)+"/с"); var total=m.Torrent?.Size ?? 0; var received=(long)(total*Math.Clamp(m.Progress,0,100)/100.0); var etaSeconds=rate>0?Math.Max(0,(total-received)/rate):0; var etaHours=(long)(etaSeconds/3600); var eta=rate>0?$"{etaHours:00}:{(int)(etaSeconds%3600)/60:00}:{(int)etaSeconds%60:00}":"—"; Set(g,4,$"{FormatSize(received)} / {FormatSize(total)}{Environment.NewLine}Осталось: {eta}");
            item.Visibility=(selectedView=="Все загрузки"||(selectedView=="Загружаются"&&m.Progress<100)||(selectedView=="Завершённые"&&m.Progress>=100))&&name.Text.Contains(SearchBox.Text,StringComparison.OrdinalIgnoreCase)?Visibility.Visible:Visibility.Collapsed;
        }
        int count=rows.Values.Count(x=>x.Visibility==Visibility.Visible); TorrentList.Visibility=count>0?Visibility.Visible:Visibility.Collapsed; EmptyState.Visibility=count==0?Visibility.Visible:Visibility.Collapsed;
        EmptyTitle.Text=selectedView switch {"Загружаются"=>"Нет активных загрузок","Завершённые"=>"Нет завершённых загрузок",_=>"Пока нет загрузок"}; EmptyDescription.Text=selectedView=="Завершённые"?"Здесь появятся завершённые загрузки":"Добавьте .torrent файл или magnet-ссылку"; PageTitle.Text=selectedView;
    }
    private static void Cell(Grid g,string s,int c){var t=new TextBlock{Text=s,VerticalAlignment=VerticalAlignment.Center,FontSize=12,TextWrapping=TextWrapping.Wrap};Grid.SetColumn(t,c);g.Children.Add(t);}
    private static void Set(Grid g,int c,string s){if(g.Children.Cast<UIElement>().FirstOrDefault(x=>Grid.GetColumn(x)==c) is TextBlock t)t.Text=s;}
    private static string FormatSize(long n){string[] u={"Б","КБ","МБ","ГБ","ТБ"};double v=n;int i=0;while(v>=1024&&i<u.Length-1){v/=1024;i++;}return $"{v:0.#} {u[i]}";}
    private void AllTab_Click(object s,RoutedEventArgs e){selectedView="Все загрузки";RefreshRows();} private void ActiveTab_Click(object s,RoutedEventArgs e){selectedView="Загружаются";RefreshRows();} private void DoneTab_Click(object s,RoutedEventArgs e){selectedView="Завершённые";RefreshRows();}
    private void ChooseFolder_Click(object s,RoutedEventArgs e){using var d=new System.Windows.Forms.FolderBrowserDialog{SelectedPath=downloadFolder};if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK){downloadFolder=d.SelectedPath;FolderPath.Text=downloadFolder;SaveFolder(downloadFolder);}}
    private void SearchBox_TextChanged(object s,TextChangedEventArgs e)=>RefreshRows();
}














