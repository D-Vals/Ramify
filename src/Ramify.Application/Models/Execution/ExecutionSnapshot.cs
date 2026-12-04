#nullable enable

using System;
using System.Collections.Generic;
using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Models.Execution;

public enum ExecutionStatus { Idle, Ready, Paused, Completed, Faulted, Stopped, LimitReached }
public enum ExecutionSeverity { Info, Warning, Error }
public enum MemoryEventKind { Read, Write, Allocate, Release, Fault }

public sealed record SourceSpan(int Offset, int Length, int Line, int Column);
public sealed record ExecutionDiagnostic(string Code, ExecutionSeverity Severity,
    string Message, SourceSpan? Span, string? Address, int? Length);
public sealed record MemoryEventSnapshot(MemoryEventKind Kind, string? Address,
    int? Length, string? AllocationId, SourceSpan? Span);
public sealed record VariableSnapshot(string Name, string Type, string Address,
    string? Value, bool IsInitialized, string? PointerState);
public sealed record ExecutionSnapshot(Guid? ExecutionId, ExecutionStatus Status,
    int StatementsExecuted, SourceSpan? CurrentStatement, SourceSpan? NextStatement,
    SimulationSnapshot Memory, IReadOnlyList<VariableSnapshot> Variables,
    IReadOnlyList<string> Output, IReadOnlyList<ExecutionDiagnostic> Diagnostics,
    IReadOnlyList<MemoryEventSnapshot> Events, bool EventsTruncated);
public sealed record ProgramLoadResult(bool Accepted, ExecutionSnapshot Snapshot,
    IReadOnlyList<ExecutionDiagnostic> Diagnostics);
