using System.ComponentModel;
using System.Windows;

namespace LinkShare;

public partial class MainWindow
{
    readonly DriveQueue driveQueue;
    static readonly Peer Here = new(Environment.MachineName,"local");
    HashSet<string> available = new();
    bool mapping;
    record TargetItem(Peer Peer,string Label);
    record MappingItem(DriveSlot Slot,string Label);
    record JobItem(DriveJob Job,string Target,string Action,string Path,string Result,string Created);

    static string DriveText(DriveResult result)
    {
        string text = result.Status switch
        {
            DriveStatus.Pending => Ui.Pick("En attente du poste","Waiting for computer"),
            DriveStatus.Sending => Ui.Pick("En cours","In progress"),
            DriveStatus.Mapped => Ui.Pick("Monté","Mapped"),
            DriveStatus.Removed => Ui.Pick("Déconnecté","Disconnected"),
            DriveStatus.Existing => Ui.Pick("Déjà monté","Already mapped"),
            DriveStatus.Conflict => Ui.Pick("Conflit de lettre, chemin ou persistance","Letter, path or persistence conflict"),
            DriveStatus.Declined => Ui.Pick("Refusé","Declined"),
            DriveStatus.Canceled => Ui.Pick("Annulé","Canceled"),
            DriveStatus.Unknown => Ui.Pick("Résultat inconnu · vérifier le poste","Unknown result · check target"),
            DriveStatus.Busy => Ui.Pick("Poste occupé · réessayer","Busy · retry"),
            _ => Ui.Pick("Échec","Failed")
        };
        return text + (result.Error == 0 ? "" : $" · {result.Error} " + new Win32Exception(result.Error).Message);
    }

    static string DriveSummary(DriveRequest r) =>
        (r.Remove ? Ui.Pick("Déconnecter","Disconnect") : Ui.Pick("Monter","Map")) +
        " · " + (r.Letter == "" ? "Auto" : r.Letter+":") + " → " + r.Path +
        (r.Remove ? Ui.Pick(" · retirer aussi la reconnexion"," · also remove reconnect setting")
          : r.Persistent ? Ui.Pick(" · à chaque connexion"," · at sign-in") : Ui.Pick(" · session actuelle"," · this session"));

    void ShowJobs()
    {
        var selected = (DriveJobs.SelectedItem as JobItem)?.Job.Id;
        var rows = driveQueue.Jobs.Reverse().Select(j => new JobItem(j,j.Target.Address,
            j.Request.Remove ? Ui.Pick("Retrait","Disconnect") : Ui.Pick("Montage","Map"),
            ((j.Result.Letter.Length > 0 ? j.Result.Letter : j.Request.Letter) is {Length:1} l ? l+":" : "Auto")
                +"  "+j.Request.Path,DriveText(j.Result),j.Created.ToString("g"))).ToList();
        DriveJobs.ItemsSource = rows;
        DriveJobs.SelectedItem = rows.Find(x=>x.Job.Id==selected);
    }

    void DriveDetails(object sender,RoutedEventArgs e)
    {
        if (DriveJobs.SelectedItem is JobItem row) DriveNotice.Text = DriveSummary(row.Job.Request)+" · "+row.Result;
    }

    void ShowTargets()
    {
        var chosen = Targets.SelectedItems.Cast<TargetItem>().Select(x=>x.Peer.Code).ToHashSet();
        var rows = new List<TargetItem>{ new(Here,Ui.Pick("Ce PC","This PC")+" · "+Here.Address) };
        if (network != null)
            rows.AddRange(network.Peers.OrderBy(p=>p.Address).Select(p => new TargetItem(p,p.Address +
                (available.Contains(p.Code) ? Ui.Pick(" · En ligne"," · Online") : Ui.Pick(" · Différé"," · Deferred")))));
        Targets.ItemsSource = rows;
        foreach (var row in rows.Where(r=>chosen.Contains(r.Peer.Code))) Targets.SelectedItems.Add(row);
    }

    async void RefreshDrives(object sender,RoutedEventArgs e)
    {
        ShowTargets();
        ShowJobs();
        DriveNotice.Text = network == null
            ? Ui.Pick("Activez Réseau pour déployer sur les postes associés.","Enable networking to deploy to paired computers.")
            : Ui.Pick("Chaque poste confirme dans sa session. Les demandes hors ligne sont conservées.",
                "Each computer confirms in its session. Offline requests are saved.");
        if (testing) return;
        try
        {
            var slots = await Task.Run(DriveMapping.Scan);
            Mappings.ItemsSource = slots.Where(x=>x.Path != null).Select(x=>new MappingItem(x,
                x.Letter+":  "+x.Path+(x.Connected ? "" : Ui.Pick(" · Déconnecté"," · Disconnected"))+
                (x.Persistent ? Ui.Pick(" · Reconnexion"," · Reconnect") : ""))).ToList();
        }
        catch (Exception ex) { DriveNotice.Text = ex.Message; }
    }

    void SelectMapping(object sender,RoutedEventArgs e)
    {
        if (Mappings.SelectedItem is not MappingItem item) return;
        Unc.Text = item.Slot.Path;
        Letter.Text = item.Slot.Letter;
        Remember.IsChecked = item.Slot.Persistent;
    }

    void MapDrive(object sender,RoutedEventArgs e) => Submit(false);
    void UnmapDrive(object sender,RoutedEventArgs e) => Submit(true);

    async void Submit(bool remove)
    {
        var targets = Targets.SelectedItems.Cast<TargetItem>().Select(x=>x.Peer).ToArray();
        var request = new DriveRequest(Unc.Text.Trim(),Letter.Text.Trim().ToUpperInvariant(),Remember.IsChecked==true,remove);
        await SubmitJobs(targets,request);
    }

    async Task SubmitJobs(Peer[] targets,DriveRequest request)
    {
        try
        {
            if (targets.Length == 0) { DriveNotice.Text = Ui.Pick("Choisissez au moins un poste.","Select at least one computer."); return; }
            DriveMapping.Validate(request);
            string summary = DriveSummary(request)+"\n"+string.Join(", ",targets.Select(t=>t.Address));
            if (!await Confirm(summary)) return;
            var remote = targets.Where(p=>p!=Here).ToArray();
            if (remote.Length != 0)
            {
                if (network == null || remote.Any(p=>!network.Peers.Contains(p)))
                    throw new InvalidOperationException(Ui.Pick("Vérifiez les associations.","Check paired computers."));
                driveQueue.Add(remote,request);
                DispatchDrives(network);
            }
            if (targets.Contains(Here))
            {
                driveQueue.Add([Here],request);
                var job = driveQueue.Jobs.Last();
                driveQueue.Set(job.Id,new(DriveStatus.Sending));
                ShowJobs();
                DriveResult result;
                try { result = await Task.Run(()=>DriveMapping.Apply(request)); }
                catch { driveQueue.Set(job.Id,new(DriveStatus.Failed)); throw; }
                driveQueue.Set(job.Id,result);
                RefreshDrives(this,new RoutedEventArgs());
                DriveNotice.Text = DriveText(result);
            }
            ShowJobs();
        }
        catch (Exception ex) { DriveNotice.Text = ex.Message; }
    }

    void CancelDrive(object sender,RoutedEventArgs e)
    {
        if (DriveJobs.SelectedItem is not JobItem item || item.Job.Result.Status != DriveStatus.Pending)
        { DriveNotice.Text = Ui.Pick("Sélectionnez une demande en attente.","Select a pending request."); return; }
        try { driveQueue.Set(item.Job.Id,new(DriveStatus.Canceled)); ShowJobs(); }
        catch (Exception ex) { DriveNotice.Text = ex.Message; }
    }

    async void RetryDrive(object sender,RoutedEventArgs e)
    {
        if (DriveJobs.SelectedItem is not JobItem item || item.Job.Result.Status is DriveStatus.Pending or DriveStatus.Sending)
        { DriveNotice.Text = Ui.Pick("Sélectionnez une demande terminée.","Select a completed request."); return; }
        await SubmitJobs([item.Job.Target],item.Job.Request);
    }

    void DispatchDrives(PeerNetwork service)
    {
        if (service != network) return;
        try
        {
            var ready = driveQueue.Ready(available).ToArray();
            if (ready.Length == 0) return;
            foreach (var job in ready)
            {
                if (!service.Peers.Contains(job.Target))
                { driveQueue.Set(job.Id,new(DriveStatus.Canceled)); continue; }
                driveQueue.Set(job.Id,new(DriveStatus.Sending));
                _ = Deliver(service,job);
            }
            if (Nav.SelectedIndex == 7) ShowJobs();
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    async Task Deliver(PeerNetwork service,DriveJob job)
    {
        DriveResult result;
        try { result = await service.Deploy(job.Target,job.Request); }
        catch (Exception) { result = new(DriveStatus.Unknown); }
        try
        {
            driveQueue.Set(job.Id,result);
            if (Nav.SelectedIndex == 7) ShowJobs();
            if (result.Status != DriveStatus.Pending) Notify(job.Target.Address,DriveText(result));
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    Task<DriveResult> AskDrive(Peer peer,DriveRequest request,CancellationToken token) =>
        Dispatcher.InvokeAsync(async () =>
        {
            if (mapping || decision != null) return new DriveResult(DriveStatus.Busy);
            mapping = true;
            try
            {
                var service = network;
                var plan = await Task.Run(()=>DriveMapping.Plan(request,DriveMapping.Scan()));
                if (plan.Status != DriveStatus.Pending)
                {
                    Info(peer.Address+" · "+DriveSummary(request)+" · "+DriveText(plan));
                    return plan;
                }
                var exact = request with { Letter=plan.Letter };
                string question = Ui.Pick("Demande de lecteur réseau de ","Network drive request from ")+
                    peer.Address+" ("+peer.Code[..8]+")\n"+DriveSummary(exact)+"\n"+
                    Ui.Pick("Utiliser votre session Windows pour cette opération ?","Use your Windows session for this operation?");
                if (service == null || network != service || token.IsCancellationRequested ||
                    !await Confirm(question,true) || network != service || token.IsCancellationRequested ||
                    !service.Peers.Contains(peer)) return new DriveResult(DriveStatus.Declined);
                var result = await Task.Run(()=>DriveMapping.Apply(exact));
                if (Nav.SelectedIndex == 7) RefreshDrives(this,new RoutedEventArgs());
                Info(DriveSummary(exact)+" · "+DriveText(result));
                return result;
            }
            catch (Exception ex) { Info(ex.Message); return new DriveResult(DriveStatus.Failed); }
            finally { mapping = false; }

        }).Task.Unwrap();
}
