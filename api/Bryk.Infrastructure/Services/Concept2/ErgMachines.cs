using System.Collections.Concurrent;
using System.Text.Json;
using Bryk.Application.Common;
using Bryk.Application.Connections.Concept2;
using Bryk.Application.Exceptions;
using Dynastream.Fit;
using File = System.IO.File;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace Bryk.Infrastructure.Services.Concept2;

public sealed class ErgMachines(ICurrentUserService user, IConcept2Client client, Concept2Service service,
    IMemoryCache cache, IConfiguration config) : IErgMachines
{
    private sealed record Registry(List<ErgMachine> Machines, Dictionary<string, Guid> Assignments);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();

    public Task<WorkoutMachine> ReadAsync(long resultId, string sport, CancellationToken ct)
        => ResolveAsync(resultId, sport, null, ct);

    public Task<WorkoutMachine> SaveAsync(long resultId, MachineChoice choice, CancellationToken ct)
        => ResolveAsync(resultId, choice.Sport, choice, ct);

    private async Task<WorkoutMachine> ResolveAsync(long resultId, string sport, MachineChoice? choice, CancellationToken ct)
    {
        if (sport is not ("Rowing" or "Bike" or "SkiErg"))
            throw new ValidationException(["Choose a supported machine type."]);
        var athlete = user.GetCurrentAthleteId();
        var host = client.Host;
        if (host is not ("log.concept2.com" or "log-dev.concept2.com"))
            throw new InvalidOperationException("Concept2 is not configured.");
        var root = config["Concept2:MachineDirectory"] ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".bryk", "erg-machines");
        var file = Path.Combine(root, $"{host}-{athlete:N}.json");
        var cacheKey = ("erg-monitor", athlete, host, resultId);
        if (!cache.TryGetValue(cacheKey, out uint? serial))
        {
            try
            {
                var bytes = await service.ExportAsync(resultId, "fit", ct);
                serial = MonitorSerial(bytes);
                cache.Set(cacheKey, serial, TimeSpan.FromHours(3));
            }
            catch (Concept2ApiException ex) when (ex.Status == 404) { }
        }
        var workout = $"{sport}/result/{resultId}";
        var monitor = serial.HasValue ? $"{sport}/monitor/{serial}" : null;
        var gate = Gates.GetOrAdd(file, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var registry = File.Exists(file)
                ? JsonSerializer.Deserialize<Registry>(await File.ReadAllTextAsync(file, ct)) ?? throw new InvalidDataException()
                : new Registry([], []);
            Guid? selected = registry.Assignments.TryGetValue(workout, out var match) ||
                (monitor != null && registry.Assignments.TryGetValue(monitor, out match)) ? match : null;
            if (choice != null)
            {
                var machine = choice.MachineId.HasValue
                    ? registry.Machines.Find(m => m.Id == choice.MachineId && m.Sport == sport)
                      ?? throw new ValidationException(["Choose a saved machine of this type."])
                    : null;
                if (choice.Name != null || machine == null)
                {
                    var name = choice.Name?.Trim();
                    var location = choice.Location?.Trim() ?? "";
                    if (string.IsNullOrEmpty(name) || name.Length > 80 || location.Length > 120)
                        throw new ValidationException(["Enter a machine name up to 80 characters and a location up to 120 characters."]);
                    // Repeated submissions of the same custom name and location reuse the saved entry.
                    machine ??= registry.Machines.Find(m => m.Sport == sport && m.Name == name && m.Location == location);
                    var updated = new ErgMachine(machine?.Id ?? Guid.NewGuid(), sport, name, location);
                    registry.Machines.RemoveAll(m => m.Id == updated.Id);
                    registry.Machines.Add(updated);
                    machine = updated;
                }
                selected = machine.Id;
                if (monitor != null)
                {
                    registry.Assignments[monitor] = machine.Id;
                    registry.Assignments.Remove(workout);
                }
                else registry.Assignments[workout] = machine.Id;
                Directory.CreateDirectory(root);
                var temp = file + "." + Guid.NewGuid().ToString("N");
                try
                {
                    await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(registry), ct);
                    File.Move(temp, file, true);
                }
                finally { File.Delete(temp); }
            }
            return new(registry.Machines.Where(m => m.Sport == sport).OrderBy(m => m.Name).ToList(), selected, monitor != null);
        }
        finally { gate.Release(); }
    }

    private static uint? MonitorSerial(byte[] bytes)
    {
        var serials = new HashSet<uint>();
        var decode = new Decode();
        var broadcaster = new MesgBroadcaster();
        decode.MesgEvent += broadcaster.OnMesg;
        decode.MesgDefinitionEvent += broadcaster.OnMesgDefinition;
        broadcaster.DeviceInfoMesgEvent += (_, e) =>
        {
            var device = new DeviceInfoMesg(e.mesg);
            if (device.GetManufacturer() == Manufacturer.Concept2 && device.GetSerialNumber() is uint serial && serial > 1 && serial != uint.MaxValue)
                serials.Add(serial);
        };
        try
        {
            using var stream = new MemoryStream(bytes);
            return decode.Read(stream) && serials.Count == 1 ? serials.Single() : null;
        }
        catch (FitException) { return null; }
        catch (EndOfStreamException) { return null; }
    }
}
