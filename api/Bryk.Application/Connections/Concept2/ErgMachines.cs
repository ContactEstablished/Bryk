namespace Bryk.Application.Connections.Concept2;

public record ErgMachine(Guid Id, string Sport, string Name, string Location);
public record MachineChoice(string Sport, Guid? MachineId, string? Name, string? Location);
public record WorkoutMachine(IReadOnlyList<ErgMachine> Machines, Guid? Selected, bool MonitorDetected);

public interface IErgMachines
{
    Task<WorkoutMachine> ReadAsync(long resultId, string sport, CancellationToken ct);
    Task<WorkoutMachine> SaveAsync(long resultId, MachineChoice choice, CancellationToken ct);
}
