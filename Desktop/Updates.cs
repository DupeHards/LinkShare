using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace LinkShare;

public partial class MainWindow
{
    void OpenReleases(object sender,RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/DupeHards/LinkShare/releases") { UseShellExecute=true });
        }
        catch (Exception ex) { HashResult.Text=ex.Message; }
    }

    void ClearHashResult(object sender,RoutedEventArgs e)
    {
        if (HashResult!=null) HashResult.Text="";
    }

    async void VerifyUpdate(object sender,RoutedEventArgs e)
    {
        HashResult.Text="";
        string expected=ExpectedHash.Text;
        if (expected.Length!=64 || !expected.All(char.IsAsciiHexDigit))
        {
            HashResult.Text=Ui.Pick("Empreinte SHA-256 invalide.","Invalid SHA-256 checksum.");
            return;
        }
        var picker=new OpenFileDialog { Filter="LinkShare|*.exe;*.msi;*.zip" };
        if (picker.ShowDialog(this)!=true) return;
        VerifyButton.IsEnabled=ExpectedHash.IsEnabled=false;
        try
        {
            HashResult.Text=Ui.Pick("Vérification…","Checking…");
            bool matches=await Task.Run(()=>Transfer.VerifyAsync(picker.FileName,expected));
            HashResult.Text=Path.GetFileName(picker.FileName)+" · "+(matches ?
                Ui.Pick("Empreinte conforme.","Checksum matches.") :
                Ui.Pick("Empreinte différente. N’utilisez pas ce fichier.","Checksum mismatch. Do not use this file."));
        }
        catch(Exception ex) { HashResult.Text=ex.Message; }
        finally { VerifyButton.IsEnabled=ExpectedHash.IsEnabled=true; }
    }
}
