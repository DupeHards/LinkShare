namespace LinkShare.Core;

public static class Transfer
{
    public static async Task CopyAsync(string source, string folder)
    {
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            throw new DirectoryNotFoundException(Ui.Pick("Choisissez un dossier existant avec un chemin absolu.", "Choose an existing folder with an absolute path."));
        var target = Path.Combine(folder, Path.GetFileName(source));
        if (File.Exists(target)) throw new IOException(Ui.Pick("Fichier déjà présent.", "File already exists."));
        var temp = Path.Combine(folder, Guid.NewGuid() + ".partial");
        bool created = false;
        try
        {
            await using (var input = File.OpenRead(source))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                await input.CopyToAsync(output).ConfigureAwait(false);
            }
            File.Move(temp, target);
        }
        finally { if (created && File.Exists(temp)) File.Delete(temp); }
    }
}
