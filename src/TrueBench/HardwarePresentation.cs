using System.Text.RegularExpressions;
namespace TrueBench;

// Presentation only: leave original inventory strings and scoring inputs untouched.
internal record HardwareCard(string Category, string Name, string[] Details);
internal static class HardwarePresentation {
 static string Clean(string? value) => Regex.Replace(value ?? "", @"\s+", " ").Trim();
 static string Known(string? value) => string.IsNullOrWhiteSpace(value) ? "Not reported" : Clean(value);
 static string[] Parts(string value) => value.Split('·', StringSplitOptions.TrimEntries);
 static string CpuName(string raw) {
  var name=Regex.Replace(Parts(raw)[0], @"\s*\([^)]*C/[^)]*T\)\s*$", "", RegexOptions.IgnoreCase);
  name=Regex.Replace(Clean(name), @"\s+\d+[- ]Core Processor$", "", RegexOptions.IgnoreCase);
  return Known(name);
 }
 static string Detail(string value) {
  if(value.StartsWith("L2 ")) return "L2 cache: "+value[3..];
  if(value.StartsWith("L3 ")) return "L3 cache: "+value[3..];
  if(value.StartsWith("rated ")) return "Rated clock (WMI): "+value[6..];
  if(value.StartsWith("driver ")) return "Driver version: "+value[7..];
  if(value.StartsWith("dedicated ")) return "Dedicated graphics memory: "+value[10..];
  if(value.StartsWith("shared limit ")) return "Shared system memory limit: "+value[13..];
  return Known(value);
 }
 // Only display a generation or speed when all reported modules agree.
 static string MemoryName(Hardware h) {
  if(h.RamGiB<=0)return "Capacity not reported";
  var modules=h.Extended?.Where(e=>e.Category=="Memory").ToArray()??Array.Empty<DeviceDetails>();
  string? Uniform(string prefix){
   if(modules.Length==0 || (h.Memory.Length>0 && modules.Length!=h.Memory.Length))return null;
   var values=modules.Select(m=>m.Details.FirstOrDefault(d=>d.StartsWith(prefix,StringComparison.Ordinal))?[prefix.Length..]).ToArray();
   return values.All(v=>!string.IsNullOrWhiteSpace(v))&&values.Distinct().Count()==1?values[0]:null;
  }
  var type=Uniform("Memory type (SMBIOS): ");
  var rate=Uniform("Configured data rate (WMI): ");
  // Older saved runs have only the original WMI module strings.
  if(rate==null && modules.Length==0 && h.Memory.Length>0){
   var rates=h.Memory.Select(m=>Regex.Match(m,@"(?:^|·)\s*configured\s+([1-9][0-9]*)\s*\(WMI\)",RegexOptions.IgnoreCase)).ToArray();
   if(rates.All(m=>m.Success)&&rates.Select(m=>m.Groups[1].Value).Distinct().Count()==1)rate=rates[0].Groups[1].Value+" MT/s";
  }
  return $"{h.RamGiB:0.#} GB{(type==null?"":" "+type)} RAM{(rate==null?"":" "+rate)}";
 }
 public static HardwareCard[] Cards(Hardware h) {
  var cards=new List<HardwareCard>();
  foreach(var cpu in h.Cpu.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)) {
   var parts=Parts(cpu);var details=new List<string>();
   var count=Regex.Match(parts[0],@"\(([^)]*?)C/([^)]*?)T\)\s*$",RegexOptions.IgnoreCase);
   if(count.Success){details.Add("Cores: "+count.Groups[1].Value);details.Add("Threads: "+count.Groups[2].Value);}
   details.AddRange(parts.Skip(1).Select(Detail));
   cards.Add(new("Processor",CpuName(cpu),details.ToArray()));
  }
  if(!cards.Any(c=>c.Category=="Processor"))cards.Add(new("Processor","Not reported",Array.Empty<string>()));
  // WMI provides driver records; DXGI provides memory records. Merge only a unique exact name match.
  var gpuGroups=h.Gpus.Where(s=>!string.IsNullOrWhiteSpace(s)).Select(Parts).GroupBy(p=>Clean(p[0]),StringComparer.OrdinalIgnoreCase);
  foreach(var group in gpuGroups) {
   var entries=group.ToArray();var memory=entries.Where(p=>p.Skip(1).Any(x=>x.StartsWith("dedicated "))).ToArray();
   var drivers=entries.Where(p=>p.Skip(1).Any(x=>x.StartsWith("driver "))).ToArray();
   if(memory.Length==1 && drivers.Length<=1 && entries.Length==memory.Length+drivers.Length) {
    cards.Add(new("Graphics",group.Key,entries.SelectMany(p=>p.Skip(1)).Select(Detail).ToArray()));
   } else if(entries.Length==1) {
    cards.Add(new("Graphics",group.Key,entries[0].Skip(1).Select(Detail).ToArray()));
   } else {
    // Do not guess which identical-name adapter owns a driver or memory record.
    cards.Add(new("Graphics",group.Key,new[]{"Multiple inventory records; individual adapter matching is ambiguous."}.Concat(entries.Select(p=>string.Join(" · ",p.Skip(1).Select(Detail)))).ToArray()));
   }
  }
  if(!cards.Any(c=>c.Category=="Graphics"))cards.Add(new("Graphics","Not reported",Array.Empty<string>()));
  var ramDetails=h.Memory.Select((m,i)=>$"Module {i+1}: {Clean(m)}").ToList();
  cards.Add(new("Memory",MemoryName(h),ramDetails.ToArray()));
  int diskIndex=0;
  foreach(var disk in h.Disks.Where(x=>!x.StartsWith("Windows volume:",StringComparison.OrdinalIgnoreCase))) {
   var p=Parts(disk);diskIndex++;
   var capacity=p.Length>1?p[1]:"";
   var name=Known(p[0]);
   cards.Add(new($"Storage · drive {diskIndex}",name+(capacity.Length>0?" · "+capacity:""),p.Skip(1).Select((v,i)=>i==0?"Capacity: "+v:i==1?"Interface: "+v:i==2?"Media: "+v:v).ToArray()));
  }
  if(diskIndex==0)cards.Add(new("Storage","No physical drives reported",Array.Empty<string>()));
  foreach(var volume in h.Disks.Where(x=>x.StartsWith("Windows volume:",StringComparison.OrdinalIgnoreCase))) {
   var p=Parts(volume);cards.Add(new("System drive",Known(p[0]["Windows volume:".Length..]),p.Skip(1).ToArray()));
  }
  var board=Known(h.Board);var boardName=Regex.Replace(board,@"^ASUSTeK COMPUTER INC\.\s*","ASUS ",RegexOptions.IgnoreCase);
  cards.Add(new("Motherboard",boardName,new[]{"Reported manufacturer / product: "+board}));
  // OSVersion reports NT kernel version, not a reliable marketing name for every Windows SKU.
  cards.Add(new("Operating system","Windows",new[]{"Reported OS version: "+Known(h.Os)}));
  // Match only unique names; duplicated model names remain unassigned rather than guessed.
  if(h.Extended is {Length:>0} extra){
   for(int i=0;i<cards.Count;i++){
    var c=cards[i];var matches=extra.Where(e=>c.Category switch{
     "Processor"=>e.Category=="Processor"&&string.Equals(CpuName(e.Name),c.Name,StringComparison.OrdinalIgnoreCase),
     "Graphics"=>e.Category=="Graphics"&&string.Equals(Clean(e.Name),c.Name,StringComparison.OrdinalIgnoreCase),
     "Motherboard"=>e.Category=="Motherboard",
     "Operating system"=>e.Category=="Operating system",
     _ when c.Category.StartsWith("Storage ·")=>e.Category=="Storage"&&(c.Name==Clean(e.Name)||c.Name.StartsWith(Clean(e.Name)+" · ",StringComparison.OrdinalIgnoreCase)),
     _=>false}).ToArray();
    var details=c.Details.ToList();
    if(c.Category=="Memory")foreach(var e in extra.Where(e=>e.Category=="Memory")){details.Add(e.Name+" (extended inventory)");details.AddRange(e.Details.Select(v=>"  "+v));}
    else if(matches.Length>0){
     bool ambiguous=(c.Category=="Processor"||c.Category=="Graphics"||c.Category.StartsWith("Storage ·"))&&(matches.Length!=1||cards.Count(x=>x.Name==c.Name&&x.Category.Split('·')[0].Trim()==c.Category.Split('·')[0].Trim())!=1||c.Details.Any(v=>v.StartsWith("Multiple inventory records")));
     if(ambiguous)details.Add("Extended device matching ambiguous; see diagnostic JSON.");else details.AddRange(matches.SelectMany(e=>e.Details));
    }
    var name=c.Category=="Operating system"&&matches.Length==1?Known(matches[0].Name).Replace("Microsoft ",""):c.Name;
    if(c.Category.StartsWith("Storage ·")&&matches.Length==1&&!details.Any(v=>v.StartsWith("Extended device matching ambiguous"))){var model=matches[0].Details.FirstOrDefault(v=>v.StartsWith("Model: "));if(model!=null){var suffix=c.Name.IndexOf(" · ",StringComparison.Ordinal);name=model[7..]+(suffix>=0?c.Name[suffix..]:"");}}
    cards[i]=c with{Name=name,Details=details.Distinct().ToArray()};
   }
  }
  return cards.ToArray();
 }
 public static string Summary(Hardware h,HardwareCard[] cards) {
  var cpu=string.Join(" / ",cards.Where(c=>c.Category=="Processor").Select(c=>c.Name));
  var gpu=string.Join(" / ",cards.Where(c=>c.Category=="Graphics").Select(c=>c.Name));
  return $"{cpu}  •  {MemoryName(h)}\n{gpu}";
 }
}
