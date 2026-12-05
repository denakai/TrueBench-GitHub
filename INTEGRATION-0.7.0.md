# TrueBench 0.7.0 — integration preview

Extract over existing C:\TrueBench, then run Build.ps1. Do not delete publish or Projects. The external graphics engines do not need rebuilding. Run complete benchmark runs 38 workloads (5 CPU, 16 memory, 4 storage, 3 gaming, 10 workstation). Scores remain disabled.

Each run is inserted in SQLite before execution and updated after every workload. Cancellation records remaining workloads as not_run; a running checkpoint from an interrupted application is displayed as interrupted in history. Completed measurements survive application interruption, barring disk/database failure. No automatic resumption. Failed, skipped and unsupported workloads remain distinct. Timeout is cooperative for in-process workloads; external processes receive a termination request and bounded exit wait. The Unreal runner's existing five-minute limit remains.

Progress is workload-count based, and remaining time is a rough estimate, not a deadline. Adapter name differences flag the run partial for review, not definitive mismatch; same names do not prove the same physical adapter. Runtime-reported RT unavailability is not an independent hardware capability probe. WMI maps the Windows logical volume to associated disk models where exposed; Storage Spaces/RAID and unusual layouts may not resolve. Workload implementations, settings and identifiers are unchanged.

Validation on Windows required: full run, cancel during a GPU workload, verify history, check disk mapping and adapter names. Cross-hardware capability probes and explicit common-adapter selection remain future work.
