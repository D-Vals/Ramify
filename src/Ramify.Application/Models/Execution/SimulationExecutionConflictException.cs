#nullable enable

using System;

namespace Ramify.Application.Models.Execution;

public sealed class SimulationExecutionConflictException : Exception
{
    public const string ExecutionActive = "EXECUTION_ACTIVE";
    public const string ExecutionNotCurrent = "EXECUTION_NOT_CURRENT";
    public const string ExecutionNotRunnable = "EXECUTION_NOT_RUNNABLE";

    public SimulationExecutionConflictException(string code)
        : base("The command conflicts with the current simulation execution state.")
    {
        Code = code switch
        {
            ExecutionActive or ExecutionNotCurrent or ExecutionNotRunnable => code,
            _ => throw new ArgumentOutOfRangeException(nameof(code))
        };
    }

    public string Code { get; }
}
