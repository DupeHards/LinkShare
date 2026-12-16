namespace LinkShare.Core;

public static class Transfer
{
    public static async Task<bool> VerifyAsync(string file,string expected)
    {
        if (expected.Length!=64 || !expected.All(char.IsAsciiHexDigit)) return false;
        await using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,
            65536,FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash=await System.Security.Cryptography.SHA256.HashDataAsync(stream).ConfigureAwait(false);
        return Convert.ToHexString(hash).Equals(expected,StringComparison.OrdinalIgnoreCase);
    }
    public static async Task CopyAsync(string source, string folder, CancellationToken token=default)
    {
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            throw new DirectoryNotFoundException(Ui.Pick("Choisissez un dossier existant avec un chemin absolu.", "Choose an existing folder with an absolute path."));
        token.ThrowIfCancellationRequested();
        var target = Path.Combine(folder, Path.GetFileName(source));
        if (File.Exists(target)) throw new IOException(Ui.Pick("Fichier déjà présent.", "File already exists."));
        var temp = Path.Combine(folder, Guid.NewGuid() + ".partial");
        bool created = false;
        try
        {
            await using (var input = new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,
                65536,FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,65536,FileOptions.Asynchronous))
            {
                created = true;
                await input.CopyToAsync(output,131072,token).ConfigureAwait(false);
                await output.FlushAsync(token).ConfigureAwait(false);
                if (output.Length!=input.Length) throw new IOException(Ui.Pick("Copie incomplète.","Incomplete copy."));
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, target);
        }
        finally { if (created && File.Exists(temp)) File.Delete(temp); }
    }
}
