using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Diagnostics;
using System.Text.Json;
using System.IO;
using Microsoft.Win32;
namespace TrueBench;
public partial class MainWindow : Window {
 bool lightTheme; double remainingEstimate; TimeSpan estimateAt; bool closingAfterRun; Hardware? hardware; CancellationTokenSource? cancellation; List<Run> history=new();
 public MainWindow(){InitializeComponent();LoadTheme();PopulateScoring();Closing+=(_,e)=>{if(cancellation!=null){e.Cancel=true;closingAfterRun=true;cancellation.Cancel();Status.Text="Cancelling before closing…";}};SourceInitialized+=(_,_)=>ApplyDarkTitleBar();Loaded+=async (_,_)=>{LoadHistory();ShowLatest();await RefreshHardware();};}
 void OpenLegalClick(object sender, RoutedEventArgs e){
  try{var folder=Path.Combine(AppContext.BaseDirectory,"Legal");if(!Directory.Exists(folder))throw new DirectoryNotFoundException(folder);Process.Start(new ProcessStartInfo(folder){UseShellExecute=true});}catch(Exception ex){MessageBox.Show(ex.Message,"Legal documents unavailable");}
 }
 // Native Windows caption styling; preserve standard window controls and snapping.
 [DllImport("dwmapi.dll")]
 static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
 void ApplyDarkTitleBar(){
  var hwnd=new WindowInteropHelper(this).Handle;
  if(hwnd==IntPtr.Zero)return;
  try{
   int dark=lightTheme?0:1;
   if(DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int))!=0)
    DwmSetWindowAttribute(hwnd,19,ref dark,sizeof(int));
   if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)){
    int caption=lightTheme?0x00F6F3EF:0x0020140D; // COLORREF: #0D1420
    int text=lightTheme?0x00251A10:0x00F8EDE5; // COLORREF: #E5EDF8
    DwmSetWindowAttribute(hwnd,35,ref caption,sizeof(int));
    DwmSetWindowAttribute(hwnd,36,ref text,sizeof(int));
   }
  }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
 }
 void Card(HardwareCard card){
  var header=new StackPanel();var label=new TextBlock{Text=card.Category.ToUpperInvariant(),FontSize=11,FontWeight=FontWeights.SemiBold};label.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");header.Children.Add(label);header.Children.Add(new TextBlock{Text=card.Name,FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,4,0,0)});
  var details=new StackPanel();var rule=new Border{Height=1,Margin=new Thickness(0,0,0,9)};rule.SetResourceReference(Border.BackgroundProperty,"BorderBrush");details.Children.Add(rule);
  foreach(var text in card.Details.DefaultIfEmpty("No additional specifications reported.")){var row=new TextBlock{Text=text,FontSize=14,Margin=new Thickness(0,3,0,3)};row.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");details.Children.Add(row);}
  var expander=new Expander{Header=header,Content=details,IsExpanded=false,Style=(Style)FindResource("HardwareExpander")};System.Windows.Automation.AutomationProperties.SetName(expander,card.Category+": "+card.Name);HardwareCards.Children.Add(expander);
 }
 async Task RefreshHardware(){Refresh.IsEnabled=false;RunButton.IsEnabled=MemoryButton.IsEnabled=CombinedButton.IsEnabled=StorageButton.IsEnabled=GpuButton.IsEnabled=WorkstationButton.IsEnabled=AllButton.IsEnabled=Diagnostic.IsEnabled=false;Status.Text="Reading Windows hardware inventory…";try{hardware=await Task.Run(Inventory.Read);HardwareCards.Children.Clear();var cards=HardwarePresentation.Cards(hardware);foreach(var card in cards)Card(card);Status.Text="Ready to benchmark.";}catch(Exception e){hardware=null;Status.Text="Inventory failed: "+e.Message;}finally{Refresh.IsEnabled=true;RunButton.IsEnabled=MemoryButton.IsEnabled=CombinedButton.IsEnabled=StorageButton.IsEnabled=GpuButton.IsEnabled=WorkstationButton.IsEnabled=AllButton.IsEnabled=Diagnostic.IsEnabled=hardware!=null;}}
 async void RefreshClick(object sender,RoutedEventArgs e)=>await RefreshHardware();
 async void RunClick(object sender,RoutedEventArgs e)=>await Execute("cpu");
 async void MemoryClick(object sender,RoutedEventArgs e)=>await Execute("mem");
 async void CombinedClick(object sender,RoutedEventArgs e)=>await Execute("both");
 async void StorageClick(object sender,RoutedEventArgs e)=>await Execute("storage");
 async void GpuClick(object sender,RoutedEventArgs e)=>await Execute("gpu");
 async void WorkstationClick(object sender,RoutedEventArgs e)=>await Execute("workstation");
 async void AllClick(object sender,RoutedEventArgs e)=>await Execute("all");
 async void DiagnosticClick(object sender,RoutedEventArgs e)=>await Execute("inventory");
 static string Kind(Run r)=>RunPresentation.Title(r);
 static string Format(Measurement m)=>$"{m.Id}   •   {(m.Value.HasValue?m.Value.Value.ToString("N2")+" "+m.Unit:m.Status)}\n{m.Note}";
 void ShowLatest(){ShowGroup("cpu.",ResultsList,CpuSummary);ShowGroup("mem.",MemoryResults,MemorySummary);ShowGroup("storage.",StorageResults,StorageSummary);ShowGpuGroups();}
 void ShowGpuGroups(){var gaming=history.FirstOrDefault(r=>r.Measurements.Any(m=>m.Id.StartsWith("gpu.")&&!m.Id.StartsWith("gpu.workstation.")));var work=history.FirstOrDefault(r=>r.Measurements.Any(m=>m.Id.StartsWith("gpu.workstation.")));var lines=new List<string>();if(gaming!=null){lines.Add($"GAMING · {gaming.Timestamp.ToLocalTime():g} · {gaming.Status}");lines.AddRange(gaming.Measurements.Where(m=>m.Id.StartsWith("gpu.")&&!m.Id.StartsWith("gpu.workstation.")).Select(Format));}if(work!=null){lines.Add($"WORKSTATION · {work.Timestamp.ToLocalTime():g} · {work.Status}");lines.AddRange(work.Measurements.Where(m=>m.Id.StartsWith("gpu.workstation.")).Select(Format));}GpuResults.ItemsSource=lines;GpuSummary.Text=lines.Count==0?"No GPU benchmark results yet.":"Latest gaming and workstation runs · raw measurements";}
 void ShowGroup(string prefix,ListBox list,TextBlock summary){var r=history.FirstOrDefault(r=>r.Measurements.Any(m=>m.Id.StartsWith(prefix)));list.ItemsSource=r?.Measurements.Where(m=>m.Id.StartsWith(prefix)).Select(Format).ToList();summary.Text=r==null?"No benchmark results yet.":$"Latest run: {r.Timestamp.ToLocalTime():g} · {r.Status} · {r.Id[..8]} · raw measurements";}
 async Task Execute(string kind){if(hardware==null||cancellation!=null)return;using var c=new CancellationTokenSource();cancellation=c;RunButton.IsEnabled=MemoryButton.IsEnabled=CombinedButton.IsEnabled=StorageButton.IsEnabled=GpuButton.IsEnabled=WorkstationButton.IsEnabled=AllButton.IsEnabled=Refresh.IsEnabled=Diagnostic.IsEnabled=false;CancelButton.IsEnabled=true;var watch=Stopwatch.StartNew();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};timer.Tick+=(_,_)=>{Elapsed.Text="Elapsed "+watch.Elapsed.ToString(@"mm\:ss")+" · estimated remaining ~"+TimeSpan.FromSeconds(Math.Max(0,remainingEstimate-(watch.Elapsed-estimateAt).TotalSeconds)).ToString(@"mm\:ss");};remainingEstimate=0;estimateAt=TimeSpan.Zero;timer.Start();ProgressBar.IsIndeterminate=false;ProgressBar.Value=0;Tabs.SelectedItem=kind=="all"?OverviewTab:DeveloperTab;DeveloperTabs.SelectedIndex=kind=="storage"?2:kind=="mem"||kind=="both"?1:kind=="inventory"?4:kind=="gpu"||kind=="workstation"?3:0;
 try{IBenchmark[] modules=kind switch{"inventory"=>new IBenchmark[]{new InventoryCheck()},"cpu"=>CpuBench.Suite(),"mem"=>MemoryBench.Suite(hardware.RamGiB),"storage"=>StorageBench.Suite(),"workstation"=>WorkstationGpuBench.Suite(),"gpu"=>new IBenchmark[]{new ExternalGpuBench(),new GardenGpuBench(),new UnrealGpuBench()},"all"=>CpuBench.Suite().Concat(MemoryBench.Suite(hardware.RamGiB)).Concat(StorageBench.Suite()).Concat(new IBenchmark[]{new ExternalGpuBench(),new GardenGpuBench(),new UnrealGpuBench()}).Concat(WorkstationGpuBench.Suite()).ToArray(),_=>CpuBench.Suite().Concat(MemoryBench.Suite(hardware.RamGiB)).ToArray()};var run=await Orchestrator.Execute(hardware,modules,new Progress<RunProgress>(p=>{Status.Text=$"{p.Completed}/{p.Total} · {p.Current}";ProgressBar.Maximum=p.Total;ProgressBar.Value=p.Completed;remainingEstimate=p.EstimatedRemainingSeconds;estimateAt=watch.Elapsed;}),c.Token,kind);LoadHistory(kind=="all"?run.Id:null);ShowLatest();Detail.Text=JsonSerializer.Serialize(WithScores(run),new JsonSerializerOptions{WriteIndented=true});Tabs.SelectedItem=kind=="all"?ResultsTab:DeveloperTab;Status.Text=$"{Kind(run)} run {run.Status}; saved to Results.";}catch(Exception ex){Status.Text=ex.Message;}finally{timer.Stop();watch.Stop();Elapsed.Text="Elapsed "+watch.Elapsed.ToString(@"mm\:ss");ProgressBar.IsIndeterminate=false;cancellation=null;CancelButton.IsEnabled=false;Refresh.IsEnabled=RunButton.IsEnabled=MemoryButton.IsEnabled=CombinedButton.IsEnabled=StorageButton.IsEnabled=GpuButton.IsEnabled=WorkstationButton.IsEnabled=AllButton.IsEnabled=Diagnostic.IsEnabled=true;if(closingAfterRun){closingAfterRun=false;Close();}}}
 void CancelClick(object sender,RoutedEventArgs e){CancelButton.IsEnabled=false;cancellation?.Cancel();Status.Text="Cancelling current workload…";}
 void LoadHistory(string? openId=null){try{history=Store.Load().OrderByDescending(r=>r.Timestamp).ToList();RunCards.Children.Clear();if(history.Count==0)RunCards.Children.Add(new TextBlock{Text="No saved runs yet. Run a benchmark to get started."});foreach(var run in history)AddRunCard(run,run.Id==openId);ShowOverview();}catch(Exception e){Status.Text="History unavailable: "+e.Message;}}
 void AddRunCard(Run run,bool open){
  var exp=new Expander{Header=new TextBlock{Text=RunPresentation.Header(run),FontSize=17,FontWeight=FontWeights.SemiBold},Style=(Style)FindResource("HardwareExpander")};
  System.Windows.Automation.AutomationProperties.SetName(exp,RunPresentation.Header(run));
  exp.Expanded+=(_,e)=>{if(ReferenceEquals(e.Source,exp)&&exp.Content==null)exp.Content=BuildRunDetails(run);};
  RunCards.Children.Add(exp);exp.IsExpanded=open;
 }
 TextBlock Muted(string text)=>Muted(new TextBlock{Text=text,Margin=new Thickness(0,4,0,8)});
 TextBlock Muted(TextBlock block){block.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");return block;}
 Expander DetailSection(string name,object content){return new Expander{Header=new TextBlock{Text=name,FontSize=15,FontWeight=FontWeights.SemiBold},Content=content,Style=(Style)FindResource("HardwareExpander")};}
 StackPanel BuildRunDetails(Run run){
  var panel=new StackPanel();var rule=new Border{Height=1,Margin=new Thickness(0,0,0,8)};rule.SetResourceReference(Border.BackgroundProperty,"BorderBrush");panel.Children.Add(rule);
  panel.Children.Add(Muted($"Status: {run.Status} · {run.Measurements.Count} measurements · TrueBench {run.SuiteVersion}"+(run.ElapsedSeconds is double seconds&&double.IsFinite(seconds)&&seconds>=0?$" · {seconds/60:0.00} min":"")));
  var actions=new WrapPanel();var export=new Button{Content="Export run results",HorizontalAlignment=HorizontalAlignment.Left};export.Click+=(_,_)=>ExportRun(run);actions.Children.Add(export);
  var raw=new Button{Content="View raw JSON",Background=new SolidColorBrush(Color.FromRgb(51,65,85))};raw.Click+=(_,_)=>{Detail.Text=JsonSerializer.Serialize(WithScores(run),new JsonSerializerOptions{WriteIndented=true});Tabs.SelectedItem=DeveloperTab;DeveloperTabs.SelectedIndex=4;};actions.Children.Add(raw);panel.Children.Add(actions);
  var report=WithScores(run).ScoreSnapshot!;var indices=new[]{report.Gaming,report.Desktop,report.Workstation};
  if(indices.Any(x=>x.Value.HasValue))panel.Children.Add(new TextBlock{Text=string.Join("   ·   ",indices.Select(x=>$"{x.Name}: {(x.Value is double v?v.ToString("N0"):"Unavailable")}")),FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,12)});
  var scores=new StackPanel();scores.Children.Add(Muted("Scoring model: "+report.Version));foreach(var index in indices){scores.Children.Add(new TextBlock{Text=$"{index.Name} · {(index.Value is double v?v.ToString("N0"):"Unavailable")}",FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,4)});foreach(var component in index.Components){bool factor=component.Name.Contains("multiplier")||component.Name.Contains("retention");scores.Children.Add(new TextBlock{Text=$"{component.Name}: {(factor?component.Value.ToString("0.000")+" ×":component.Value.ToString("N0"))}",Margin=new Thickness(0,3,0,0)});}foreach(var reason in index.Reasons)scores.Children.Add(Muted(reason));}panel.Children.Add(DetailSection("Score breakdown",scores));
  var measures=new StackPanel();foreach(var m in run.Measurements)measures.Children.Add(new TextBlock{Text=Format(m),Margin=new Thickness(0,5,0,8)});if(run.Measurements.Count==0)measures.Children.Add(Muted("No measurements recorded."));panel.Children.Add(DetailSection("All measurements",measures));
  var candidates=history.Where(r=>r.Id!=run.Id).ToList();if(candidates.Count>0&&indices.Any(x=>x.Value.HasValue)){var compare=new StackPanel();var picker=new ComboBox{ItemsSource=candidates.Select(RunPresentation.Header).ToList(),Margin=new Thickness(0,4,0,8)};var result=Muted("Choose a saved run to compare scores.");picker.SelectionChanged+=(_,_)=>{int i=picker.SelectedIndex;if(i>=0&&i<candidates.Count)result.Text=CompareRuns(report,WithScores(candidates[i]).ScoreSnapshot!);};compare.Children.Add(picker);compare.Children.Add(result);panel.Children.Add(DetailSection("Compare with another run",compare));}
  return panel;
 }
 static string CompareRuns(ScoreReport a,ScoreReport b){if(a.Version!=b.Version)return "Scoring versions differ; comparison unavailable.";return string.Join("\n\n",new[]{(a.Gaming,b.Gaming),(a.Desktop,b.Desktop),(a.Workstation,b.Workstation)}.Select(pair=>pair.Item1.Value is double av&&pair.Item2.Value is double bv&&bv>0?$"{pair.Item1.Name}: {av:N0} vs {bv:N0}  ({(av/bv-1):+0.0%;-0.0%;0.0%})":$"{pair.Item1.Name}: unavailable"));}
 Run? LatestCompleteRun()=>history.Where(r=>r.Status=="completed"&&r.Measurements.Count>=38).OrderByDescending(r=>r.Timestamp).FirstOrDefault();
 void ShowOverview(){
  var latest=LatestCompleteRun();
  LastRun.Text=latest is null?"Last run - Never":$"Last run - {latest.Timestamp.ToLocalTime():d}";
  var best=PersonalBests.Select(history);
  string Display(double? v)=>v is double n?$"{n:N0}":"—";
  GamingScore.Text=Display(best.Gaming);DesktopScore.Text=Display(best.Desktop);WorkstationScore.Text=Display(best.Workstation);
 }
 void PopulateScoring(){
  ScoringPanel.Children.Add(new TextBlock{Text="How TrueBench scores your PC",FontSize=26,FontWeight=FontWeights.SemiBold});
  var intro=new TextBlock{Text="Three independent, uncapped indices. No overall score. Model: "+ScoreEngine.Version+". Reference values are synthetic development anchors, not calibrated hardware results. Overview displays the best valid score for each category from local history; those records may come from different runs.",Margin=new Thickness(0,8,0,18)};intro.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");ScoringPanel.Children.Add(intro);
  foreach(var section in ScoringExplanation.Sections){var exp=new Expander{Header=new TextBlock{Text=section.Title,FontSize=17,FontWeight=FontWeights.SemiBold},Content=new TextBlock{Text=section.Body,TextWrapping=TextWrapping.Wrap},IsExpanded=section.Title=="Normalization and validity"};exp.SetResourceReference(FrameworkElement.StyleProperty,"HardwareExpander");ScoringPanel.Children.Add(exp);}
  var refs=new StackPanel();foreach(var entry in ScoreEngine.References){var r=entry.Value;refs.Children.Add(new TextBlock{Text=$"{entry.Key}  —  {r.Value:G} {r.Unit}  ·  {(r.Lower?"lower":"higher")} is better  ·  {r.WorkloadVersion}",Margin=new Thickness(0,4,0,4)});}
  var table=new Expander{Header=new TextBlock{Text=$"Reference values ({ScoreEngine.References.Count})",FontSize=17,FontWeight=FontWeights.SemiBold},Content=refs};table.SetResourceReference(FrameworkElement.StyleProperty,"HardwareExpander");ScoringPanel.Children.Add(table);
 }

 static Run WithScores(Run r)=>r with{ScoreSnapshot=r.ScoreSnapshot??ScoreEngine.Evaluate(r)};
 string ThemePath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TrueBench","appearance.txt");
 void LoadTheme(){try{lightTheme=File.Exists(ThemePath)&&File.ReadAllText(ThemePath)=="light";}catch{}ApplyTheme();}
 void ThemeClick(object sender,RoutedEventArgs e){lightTheme=!lightTheme;ApplyTheme();try{Directory.CreateDirectory(Path.GetDirectoryName(ThemePath)!);File.WriteAllText(ThemePath,lightTheme?"light":"dark");}catch(Exception ex){Status.Text="Appearance preference could not be saved: "+ex.Message;}}
 void ApplyTheme(){var colors=lightTheme?new[]{"#EFF3F6","#FFFFFF","#101A25","#475569","#CBD5E1","#1D4ED8"}:new[]{"#0D1420","#182435","#E5EDF8","#AABBD1","#334155","#93B8FF"};string[] keys={"PageBrush","CardBrush","TextBrush","MutedBrush","BorderBrush","AccentBrush"};for(int i=0;i<keys.Length;i++)Resources[keys[i]]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));ApplyDarkTitleBar();}
 void ExportRun(Run run){var dialog=new SaveFileDialog{Filter="JSON files|*.json",FileName=$"TrueBench-{run.Id[..Math.Min(8,run.Id.Length)]}.json"};if(dialog.ShowDialog(this)==true){try{File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(WithScores(run),new JsonSerializerOptions{WriteIndented=true}));Status.Text="Exported run JSON.";}catch(Exception ex){Status.Text="Export failed: "+ex.Message;}}}
}
