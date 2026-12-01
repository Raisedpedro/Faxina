using System.Runtime.InteropServices;
using SweepKit.Core.Probes;

namespace SweepKit.Platform.Windows;

/// <summary>
/// Moves paths to the Windows Recycle Bin using SHFileOperation with FOF_ALLOWUNDO.
/// There is intentionally no permanent-delete code path in this class.
/// </summary>
public sealed class ShellTrashService : ITrashService
{
    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    public string Name => "Recycle Bin";

    public TrashResult Send(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return new TrashResult(false, "path no longer exists");
        }

        var operation = new ShFileOpStruct
        {
            wFunc = FoDelete,
            pFrom = path + '\0' + '\0',
            fFlags = (ushort)(FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi),
        };

        try
        {
            var result = ShFileOperation(ref operation);
            if (result != 0)
            {
                return new TrashResult(false, $"SHFileOperation failed with code 0x{result:X}");
            }

            if (operation.fAnyOperationsAborted != 0)
            {
                return new TrashResult(false, "operation was aborted");
            }

            return new TrashResult(true, null);
        }
        catch (Exception ex)
        {
            return new TrashResult(false, ex.Message);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW", ExactSpelling = true)]
    private static extern int ShFileOperation(ref ShFileOpStruct fileOp);
}
