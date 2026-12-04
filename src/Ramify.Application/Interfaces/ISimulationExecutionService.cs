#nullable enable

using System;
using Ramify.Application.Models.Execution;

namespace Ramify.Application.Interfaces;

public interface ISimulationExecutionService : IMemorySimulationService
{
    ExecutionSnapshot GetExecution();
    ProgramLoadResult Load(string source);
    ExecutionSnapshot RunBatch(Guid executionId);
    ExecutionSnapshot Step(Guid executionId);
    ExecutionSnapshot Stop(Guid executionId);
}
