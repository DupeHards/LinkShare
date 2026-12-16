using Microsoft.Win32;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using Forms = System.Windows.Forms;

namespace LinkShare;

public partial class MainWindow
{
    static readonly string Instance = "LinkShare04-"+WindowsIdentity.GetCurrent().User!.Value;
    readonly CancellationTokenSource lifetime = new();
    Forms.NotifyIcon? icon;
    const string Verb = @"\shell\LinkShare04";

    void StartIntegration()
    {
        icon = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application,
            Text = "LinkShare", Visible = true };
        icon.DoubleClick += (_,_) => ShowSelection([]);
        UpdateMenu();
        _ = Listen(lifetime.Token);
        Closed += (_,_) => { lifetime.Cancel(); icon.Dispose(); };
    }

    void Notify(string title,string text)
    {
        if (Notifications.IsChecked == true)
            icon?.ShowBalloonTip(4000,title,text.Length > 200 ? text[..200] : text,Forms.ToolTipIcon.Info);
    }

    static string Key(string kind) => @"Software\Classes\"+kind+Verb;

    void UpdateMenu(bool relabel = false)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key("*")+@"\command");
        if (relabel && key != null)
        {
            foreach (var kind in new[]{"Directory","*"})
            {
                using var verb = Registry.CurrentUser.OpenSubKey(Key(kind),true);
                using var command = verb?.OpenSubKey("command");
                if (command?.GetValue("") is string value &&
                    value.Equals("\""+Environment.ProcessPath+"\" --send \"%1\"",StringComparison.OrdinalIgnoreCase))
                    verb!.SetValue("",Ui.Pick("Envoyer avec LinkShare","Send with LinkShare"));
            }
        }
        ExplorerButton.Content = key == null ? Ui.Pick("Activer le clic droit", "Enable context menu") : Ui.Pick("Retirer le clic droit", "Remove context menu");
    }

    void ChangeMenu(object sender,RoutedEventArgs e)
    {
        try
        {
            string exe = Environment.ProcessPath!;
            if (Path.GetFileName(exe).Equals("dotnet.exe",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(Ui.Pick("Lancez LinkShare.exe pour activer le menu.", "Launch LinkShare.exe to enable the menu."));
            using var existing = Registry.CurrentUser.OpenSubKey(Key("*"));
            bool remove = existing != null;
            existing?.Dispose();
            foreach (var kind in new[]{"Directory","*"})
            {
                if (remove) { Registry.CurrentUser.DeleteSubKeyTree(Key(kind),false); continue; }
                using var verb = Registry.CurrentUser.CreateSubKey(Key(kind));
                verb.SetValue("",Ui.Pick("Envoyer avec LinkShare", "Send with LinkShare"));
                verb.SetValue("Icon","\""+exe+"\"");
                using var command = verb.CreateSubKey("command");
                command.SetValue("","\""+exe+"\" --send \"%1\"");
            }
            UpdateMenu();
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    static void Forward(string[] paths)
    {
        using var pipe = new NamedPipeClientStream(".",Instance,PipeDirection.Out,PipeOptions.CurrentUserOnly);
        pipe.Connect(5000);
        using var writer = new StreamWriter(pipe);
        writer.WriteLine(JsonSerializer.Serialize(paths));
    }

    async Task Listen(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Instance,PipeDirection.In,1,
                    PipeTransmissionMode.Byte,PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token);
                using var reader = new StreamReader(pipe);
                using var read = CancellationTokenSource.CreateLinkedTokenSource(token);
                read.CancelAfter(3000);
                if (await reader.ReadLineAsync(read.Token) is string json)
                    ShowSelection(JsonSerializer.Deserialize<string[]>(json) ?? []);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Incoming.Text = ex.Message; await Task.Delay(1000); }
        }
    }

    void ShowSelection(string[] paths)
    {
        Nav.SelectedIndex = 5;
        AddPaths(paths.Where(p => Path.IsPathFullyQualified(p) && (File.Exists(p) || Directory.Exists(p))));
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
}
