using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.MacOS;

public sealed class MacStartupService : IStartupService
{
    private const string Label = "com.chojema.shotdesk";

    public void SetEnabled(bool enabled)
    {
        if (!OperatingSystem.IsMacOS()) return;

        string agentsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library",
            "LaunchAgents");
        string plistPath = Path.Combine(agentsDir, $"{Label}.plist");

        if (!enabled)
        {
            if (File.Exists(plistPath))
                File.Delete(plistPath);
            return;
        }

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath)) return;

        Directory.CreateDirectory(agentsDir);
        string xml = $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key>
  <string>{Label}</string>
  <key>ProgramArguments</key>
  <array>
    <string>{System.Security.SecurityElement.Escape(exePath)}</string>
  </array>
  <key>RunAtLoad</key>
  <true/>
</dict>
</plist>
""";
        File.WriteAllText(plistPath, xml);
    }
}
