using System;
using System.IO;
using QidongqiPortable;

internal static class CrashAnalyzerTests
{
    public static int Main()
    {
        var folder = Path.Combine(Environment.CurrentDirectory, ".crash-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var session = Path.Combine(folder, "session.log");
            File.WriteAllText(session, "java.lang.UnsupportedClassVersionError: class file version 65\n" +
                "Caused by: net.fabricmc.loader.impl.discovery.ModResolutionException: Mod A requires mod B\n");
            var diagnosis = CrashAnalyzer.Analyze(session, folder, DateTime.UtcNow);
            if (!diagnosis.Contains("Java 21") || !diagnosis.Contains("缺少必需模组"))
                throw new Exception("diagnosis did not include Java and dependency hints");
            Console.WriteLine("CrashAnalyzer tests passed");
            return 0;
        }
        finally { Directory.Delete(folder, true); }
    }
}
