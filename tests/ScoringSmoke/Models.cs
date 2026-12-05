using System.Text.Json;
namespace TrueBench;
// Minimal standalone DTOs matching the production scoring inputs.
public record Hardware(string Cpu,string[] Gpus,double RamGiB,string[] Memory,string[] Disks,string Os,string Board);
public record Measurement(string Id,double? Value,string Unit,string Status,string Version,string? Note=null,JsonElement? Details=null);
public record Run(string Id,DateTimeOffset Timestamp,Hardware Hardware,List<Measurement> Measurements,string SuiteVersion,string Status,string? RunKind=null);
