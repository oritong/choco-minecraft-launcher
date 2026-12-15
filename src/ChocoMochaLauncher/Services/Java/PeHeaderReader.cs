namespace ChocoMochaLauncher.Services.Java;

using System.IO;

public static class PeHeaderReader
{
    public static ChocoMochaLauncher.Models.MachineArchitecture ReadArchitecture(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[4096];
            var count = stream.Read(header);
            if (count < 64 || header[0] != 'M' || header[1] != 'Z') return ChocoMochaLauncher.Models.MachineArchitecture.Unknown;
            var offset = BitConverter.ToInt32(header[0x3c..0x40]);
            if (offset < 0 || offset + 6 > count || header[offset] != 'P' || header[offset + 1] != 'E') return ChocoMochaLauncher.Models.MachineArchitecture.Unknown;
            return BitConverter.ToUInt16(header[(offset + 4)..(offset + 6)]) switch
            {
                0x014c => ChocoMochaLauncher.Models.MachineArchitecture.X86,
                0x8664 => ChocoMochaLauncher.Models.MachineArchitecture.X64,
                0xAA64 => ChocoMochaLauncher.Models.MachineArchitecture.Arm64,
                _ => ChocoMochaLauncher.Models.MachineArchitecture.Unknown
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return ChocoMochaLauncher.Models.MachineArchitecture.Unknown; }
    }
}
