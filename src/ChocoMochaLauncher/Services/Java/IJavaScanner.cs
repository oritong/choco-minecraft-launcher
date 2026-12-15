namespace ChocoMochaLauncher.Services.Java;

public interface IJavaScanner
{
    Task<IReadOnlyList<string>> ScanAsync(CancellationToken cancellationToken = default);
}

public interface IJavaParser
{
    ChocoMochaLauncher.Models.JavaInstallation? Parse(string javaExePath);
}
