using System.Runtime.InteropServices;

namespace RuneLingo.Core;

internal static class WindowsLanguageDetection
{
    public static string? Detect(string text)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        var guid = Marshal.AllocHGlobal(Marshal.SizeOf<Guid>());
        try
        {
            Marshal.StructureToPtr(new Guid("cf7e00b1-909b-4d95-a8f4-611f7c377702"), guid, false);
            var options = new EnumOptions { Size = (nuint)Marshal.SizeOf<EnumOptions>(), Guid = guid };
            if (MappingGetServices(ref options, out var services, out var count) < 0)
                return null;

            try
            {
                if (count == 0)
                    return null;
                var bag = new PropertyBag { Size = (nuint)Marshal.SizeOf<PropertyBag>() };
                if (MappingRecognizeText(services, text, (uint)text.Length, 0, 0, ref bag) < 0)
                    return null;

                try
                {
                    if (bag.RangeCount == 0)
                        return null;
                    var range = Marshal.PtrToStructure<DataRange>(bag.Ranges);
                    if (range.Data == 0 || range.DataSize < sizeof(char) || range.DataSize > 4096)
                        return null;
                    var names = Marshal.PtrToStringUni(range.Data, (int)(range.DataSize / sizeof(char)));
                    return names?.Split('\0', 2, StringSplitOptions.None)[0] is { Length: > 0 } first ? first : null;
                }
                finally { MappingFreePropertyBag(ref bag); }
            }
            finally { MappingFreeServices(services); }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally { Marshal.FreeHGlobal(guid); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnumOptions
    {
        public nuint Size;
        public nint Category, InputLanguage, OutputLanguage, InputScript, OutputScript, InputContentType, OutputContentType, Guid;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyBag
    {
        public nuint Size;
        public nint Ranges;
        public uint RangeCount;
        public nint ServiceData;
        public uint ServiceDataSize;
        public nint CallerData;
        public uint CallerDataSize;
        public nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataRange
    {
        public uint StartIndex, EndIndex;
        public nint Description;
        public uint DescriptionLength;
        public nint Data;
        public uint DataSize;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("elscore.dll", ExactSpelling = true)]
    private static extern int MappingGetServices(ref EnumOptions options, out nint services, out uint count);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("elscore.dll", ExactSpelling = true)]
    private static extern int MappingFreeServices(nint services);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("elscore.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MappingRecognizeText(nint service, string text, uint length, uint index, nint options, ref PropertyBag bag);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("elscore.dll", ExactSpelling = true)]
    private static extern int MappingFreePropertyBag(ref PropertyBag bag);
}
