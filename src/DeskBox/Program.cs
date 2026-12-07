using System;
using DeskBox.Services;

namespace DeskBox;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length >= 3 &&
            string.Equals(args[0], "--restore-guard", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(args[1], out int parentPid))
        {
            return NativeIconRestoreGuard.RunGuardLoop(parentPid, args[2]);
        }

        if (args.Length >= 1 &&
            string.Equals(args[0], "--restore-icons", StringComparison.OrdinalIgnoreCase))
        {
            new DesktopHostService().SetNativeDesktopIconsVisible(true);
            return 0;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
