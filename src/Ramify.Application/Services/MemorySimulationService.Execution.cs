#nullable enable

using System.Globalization;
using Ramify.Application.Models.Execution;
using Ramify.Domain.Execution;

namespace Ramify.Application.Services;

public sealed partial class MemorySimulationService
{
    private Guid? _executionId;
    private Interpreter? _interpreter;
    private bool ExecutionActive => _interpreter?.Active == true;

    public ExecutionSnapshot GetExecution()
    {
        lock (_sync) return CaptureExecution();
    }

    public ProgramLoadResult Load(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        lock (_sync)
        {
            RejectActiveExecution();
            IReadOnlyList<Statement> program;
            try
            {
                program = new Parser(Tokenizer.Scan(source)).Parse();
                new SemanticValidator().Validate(program);
            }
            catch (ProgramFault fault)
            {
                var notice = new ProgramNotice(fault.Code, false, fault.Message, fault.Location);
                return new(false, CaptureExecution(), Array.AsReadOnly(new[] { Diagnostic(notice) }));
            }

            _typed.Reset();
            _executionId = Guid.NewGuid();
            _interpreter = new Interpreter(_typed, program);
            return new(true, CaptureExecution(), Array.Empty<ExecutionDiagnostic>());
        }
    }

    public ExecutionSnapshot RunBatch(Guid executionId) => Advance(executionId, 16);

    public ExecutionSnapshot Step(Guid executionId) => Advance(executionId, 1);

    public ExecutionSnapshot Stop(Guid executionId)
    {
        lock (_sync)
        {
            RequireExecution(executionId).Stop();
            return CaptureExecution();
        }
    }

    private ExecutionSnapshot Advance(Guid executionId, int count)
    {
        lock (_sync)
        {
            var interpreter = RequireExecution(executionId);
            if (!interpreter.Active)
                throw new SimulationExecutionConflictException(SimulationExecutionConflictException.ExecutionNotRunnable);
            interpreter.Advance(count);
            return CaptureExecution();
        }
    }

    private Interpreter RequireExecution(Guid id) => _executionId == id && _interpreter is { } current
        ? current
        : throw new SimulationExecutionConflictException(SimulationExecutionConflictException.ExecutionNotCurrent);

    private void RejectActiveExecution()
    {
        if (ExecutionActive)
            throw new SimulationExecutionConflictException(SimulationExecutionConflictException.ExecutionActive);
    }

    private ExecutionSnapshot CaptureExecution()
    {
        var memory = CaptureSnapshot();
        if (_interpreter is not { } engine)
            return new(null, ExecutionStatus.Idle, 0, null, null, memory,
                Array.Empty<VariableSnapshot>(), Array.Empty<string>(), Array.Empty<ExecutionDiagnostic>(),
                Array.Empty<MemoryEventSnapshot>(), false);

        var variables = engine.Variables().Select(variable => new VariableSnapshot(variable.Name, variable.Type,
            FormatId(variable.Address), variable.Value, variable.Value is not null, variable.PointerState));
        var events = engine.Events.Select(item => new MemoryEventSnapshot(Enum.Parse<MemoryEventKind>(item.Kind.ToString()),
            FormatOptional(item.Address), item.Length, FormatOptional(item.Id), Span(item.Span)));
        return new(_executionId, Enum.Parse<ExecutionStatus>(engine.State.ToString()), engine.Completed,
            Span(engine.Current), Span(engine.Next), memory, Array.AsReadOnly(variables.ToArray()),
            Array.AsReadOnly(engine.Output.ToArray()), Array.AsReadOnly(engine.Notices.Select(Diagnostic).ToArray()),
            Array.AsReadOnly(events.ToArray()), engine.EventsTruncated);
    }

    private static SourceSpan? Span(Location? span) => span is { } location
        ? new(location.Offset, location.Length, location.Line, location.Column)
        : null;

    private static string? FormatOptional(ulong? number) => number?.ToString(CultureInfo.InvariantCulture);

    private static ExecutionDiagnostic Diagnostic(ProgramNotice notice) => new(notice.Code,
        notice.Warning ? ExecutionSeverity.Warning : ExecutionSeverity.Error, notice.Message, Span(notice.Span),
        FormatOptional(notice.Memory?.Address), notice.Memory?.Length);
}
