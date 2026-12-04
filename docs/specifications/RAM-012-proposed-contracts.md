# RAM-012 — Developer-authored contract proposals

These are complete proposed source files for the developer to commit. Existing public contracts remain locked. After approval, the implementation provides the Application validation and coordination, Infrastructure repository and migration, and UI endpoints and controls.

## `src/Ramify.Application/Models/Programs/SavedProgram.cs`

```csharp
#nullable enable

using System;
using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Models.Programs;

public sealed record SavedProgram(
    Guid Id,
    string Name,
    string Source,
    int Capacity,
    AllocationStrategyType Strategy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ModifiedAt);
```

## `src/Ramify.Application/Models/Programs/SavedProgramSummary.cs`

```csharp
#nullable enable

using System;
using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Models.Programs;

public sealed record SavedProgramSummary(
    Guid Id,
    string Name,
    int Capacity,
    AllocationStrategyType Strategy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ModifiedAt);
```

## `src/Ramify.Application/Models/Programs/SavedProgramContent.cs`

```csharp
#nullable enable

using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Models.Programs;

public sealed record SavedProgramContent(
    string Name,
    string Source,
    int Capacity,
    AllocationStrategyType Strategy);
```

## `src/Ramify.Application/Interfaces/ISavedProgramRepository.cs`

```csharp
#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ramify.Application.Models.Programs;

namespace Ramify.Application.Interfaces;

public interface ISavedProgramRepository
{
    Task<IReadOnlyList<SavedProgramSummary>> ListAsync(CancellationToken cancellationToken);
    Task<SavedProgram?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> TryAddAsync(SavedProgram program, CancellationToken cancellationToken);
    Task<SavedProgram?> UpdateAsync(Guid id, SavedProgramContent content,
        DateTimeOffset modifiedAt, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
```

`TryAddAsync` returns false only when the atomic quota check refuses admission. `GetAsync` and `UpdateAsync` return null for a missing record. `DeleteAsync` returns false for a missing record. The Application layer owns validation, server-generated IDs and UTC time. The repository preserves creation time and applies the monotonic modification rule atomically with the update. It returns independent read-only summaries and never returns EF entities. Cancellation and storage failures are distinct from expected results.

## `src/Ramify.UI/Models/Requests/SaveProgramRequest.cs`

```csharp
#nullable enable

namespace Ramify.UI.Models.Requests;

public sealed record SaveProgramRequest(
    string Name,
    string Source,
    int Capacity,
    int Strategy);
```

POST and PUT use the same request type. The server validates the numeric strategy before mapping it to the Application enum. Successful bodies use `SavedProgram` or a list of `SavedProgramSummary`. Errors use the existing JSON envelope. No additional public interfaces are required for the design-pattern or audit work.
