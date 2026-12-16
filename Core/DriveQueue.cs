using System.Text.Json;

namespace LinkShare.Core;

public record DriveJob(Guid Id,DateTime Created,Peer Target,DriveRequest Request,DriveResult Result);

public sealed class DriveQueue
{
    readonly string file;
    List<DriveJob> jobs;
    public IReadOnlyList<DriveJob> Jobs => jobs.AsReadOnly();

    public DriveQueue(string folder)
    {
        file = Path.Combine(folder,"drives.json");
        jobs = File.Exists(file) ? JsonSerializer.Deserialize<List<DriveJob>>(File.ReadAllText(file)) ?? [] : [];
        if (jobs.Any(j=>j.Result.Status == DriveStatus.Sending))
            Save(jobs.Select(j=>j.Result.Status == DriveStatus.Sending ?
                j with {Result=new(DriveStatus.Unknown)} : j).ToList());
    }

    void Save(List<DriveJob> updated)
    {
        File.WriteAllText(file+".tmp",JsonSerializer.Serialize(updated));
        File.Move(file+".tmp",file,true);
        jobs = updated;
    }

    public void Add(IEnumerable<Peer> targets,DriveRequest request)
    {
        DriveMapping.Validate(request);
        var next = jobs.ToList();
        foreach (var target in targets.DistinctBy(p=>p.Code))
        {
            if (next.Any(j=>j.Target.Code==target.Code &&
                j.Result.Status is DriveStatus.Pending or DriveStatus.Sending &&
                string.Equals(j.Request.Path,request.Path,StringComparison.OrdinalIgnoreCase) &&
                j.Request.Letter==request.Letter))
                throw new InvalidOperationException(Ui.Pick("Une demande est déjà en cours pour ce poste et ce partage.",
                    "A request is already pending for this computer and share."));
            next.Add(new(Guid.NewGuid(),DateTime.Now,target,request,new(DriveStatus.Pending)));
        }
        Save(next);
    }

    public void Set(Guid id,DriveResult result) =>
        Save(jobs.Select(j=>j.Id == id ? j with {Result=result} : j).ToList());

    public IEnumerable<DriveJob> Ready(ISet<string> online) =>
        jobs.Where(j=>j.Result.Status is DriveStatus.Pending or DriveStatus.Sending)
            .GroupBy(j=>j.Target.Code).Select(g=>g.First())
            .Where(j=>j.Result.Status==DriveStatus.Pending && online.Contains(j.Target.Code));
}
