using System;
using System.IO;
using System.Threading;

internal static class FakeAdb
{
    private static int Main(string[] args)
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string command = string.Join(" ", args);
        if (command == "devices")
            Console.WriteLine("List of devices attached\nemulator-5554\tdevice\nemulator-5556\toffline\n192.168.1.11:5555\tdevice");
        else if (command == "-s emulator-5554 exec-out screencap -p")
        {
            if (File.Exists(Path.Combine(root, "hang.txt"))) Thread.Sleep(20000);
            string screen = Path.Combine(root, "screen.png");
            using (Stream output = Console.OpenStandardOutput())
            using (FileStream png = File.OpenRead(screen)) png.CopyTo(output);
            string nextScreen = Path.Combine(root, "next-screen.png");
            if (File.Exists(nextScreen))
            {
                File.Copy(nextScreen, screen, true);
                File.Delete(nextScreen);
            }
        }
        else if (command.StartsWith("-s emulator-5554 shell input "))
            File.AppendAllText(Path.Combine(root, "inputs.txt"), command + Environment.NewLine);
        else if (command.StartsWith("-s emulator-5554 shell p=/data/local/tmp/minihero-mouse-") &&
            command.Contains(" app_process /system/bin MiniHeroMouse "))
        {
            string target = command.Substring(command.LastIndexOf("MiniHeroMouse ", StringComparison.Ordinal));
            File.AppendAllText(Path.Combine(root, "inputs.txt"), target + Environment.NewLine);
        }
        else { Console.Error.WriteLine(command); return 2; }
        return 0;
    }
}
