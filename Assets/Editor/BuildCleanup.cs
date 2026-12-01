using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// After every build, delete the folders Unity puts next to the game that must never be shipped.
// "<Name>_BurstDebugInformation_DoNotShip" holds lib_burst_generated.txt, which lists the full path
// of this project on your PC (C:\Users\...). "..._BackUpThisFolder_ButDontShipItWithYourGame" is
// IL2CPP's version of the same thing.
public class BuildCleanup : IPostprocessBuildWithReport
{
    public int callbackOrder => 1000;

    public void OnPostprocessBuild(BuildReport report)
    {
        string folder = Path.GetDirectoryName(report.summary.outputPath);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return;

        foreach (var dir in Directory.GetDirectories(folder))
        {
            string name = Path.GetFileName(dir);
            if (name.EndsWith("_DoNotShip") || name.EndsWith("_ButDontShipItWithYourGame"))
            {
                Directory.Delete(dir, true);
                Debug.Log("Build cleanup: removed " + name + " (it contains paths from this PC and must not be shipped).");
            }
        }
    }
}
