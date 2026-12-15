using System.Diagnostics;
using System.IO;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services.Java;

public sealed class PeHeaderParser : IJavaParser
{
    public JavaInstallation? Parse(string javaExePath)
    {
        try
        {
            if (!File.Exists(javaExePath)) return null;
            var info = FileVersionInfo.GetVersionInfo(javaExePath);
            if (!Version.TryParse(info.FileVersion, out var version)) version = new Version(0, 0, 0, 0);
            var folder = Path.GetDirectoryName(javaExePath);
            if (string.IsNullOrWhiteSpace(folder)) return null;
            var company = string.Join(" ", info.CompanyName, info.FileDescription, info.ProductName);
            var brand = company.Contains("Temurin", StringComparison.OrdinalIgnoreCase) || company.Contains("Eclipse", StringComparison.OrdinalIgnoreCase) ? JavaBrand.EclipseTemurin
                : company.Contains("Bellsoft", StringComparison.OrdinalIgnoreCase) ? JavaBrand.Liberica
                : company.Contains("Azul", StringComparison.OrdinalIgnoreCase) ? JavaBrand.Zulu
                : company.Contains("Amazon", StringComparison.OrdinalIgnoreCase) ? JavaBrand.Corretto
                : company.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ? JavaBrand.Microsoft
                : company.Contains("IBM", StringComparison.OrdinalIgnoreCase) ? JavaBrand.IBMSemeru
                : company.Contains("Oracle", StringComparison.OrdinalIgnoreCase) ? JavaBrand.Oracle
                : company.Contains("Alibaba", StringComparison.OrdinalIgnoreCase) ? JavaBrand.Dragonwell
                : company.Contains("Tencent", StringComparison.OrdinalIgnoreCase) ? JavaBrand.TencentKona
                : company.Contains("GraalVM", StringComparison.OrdinalIgnoreCase) ? JavaBrand.GraalVmCommunity
                : company.Contains("JetBrains", StringComparison.OrdinalIgnoreCase) ? JavaBrand.JetBrains
                : company.Contains("OpenJDK", StringComparison.OrdinalIgnoreCase) ? JavaBrand.OpenJDK
                : JavaBrand.Unknown;
            var architecture = PeHeaderReader.ReadArchitecture(javaExePath);
            return new JavaInstallation(folder, JavaInstallation.NormalizeVersion(version), brand, architecture,
                architecture is MachineArchitecture.X64 or MachineArchitecture.Arm64,
                !File.Exists(Path.Combine(folder, "javac.exe")));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
