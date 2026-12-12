using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildFish
{
    [MenuItem("Fish Arena/Build Windows Player")]
    public static void Windows()
    {
        string project=Path.GetDirectoryName(Application.dataPath);
        string path=Path.GetFullPath(Path.Combine(project,"../Release/UnityClient/FishArena.exe"));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        PlayerSettings.companyName="DYU Team 1";
        PlayerSettings.productName="Tidebite - Fish Arena";
        PlayerSettings.runInBackground=true;
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth=1120;
        PlayerSettings.defaultScreenHeight=680;
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=new[]{"Assets/Scenes/Main.unity"}, locationPathName=path,
            target=BuildTarget.StandaloneWindows64, options=BuildOptions.None
        });
        if (report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Player build: "+report.summary.result);
        Debug.Log("[build] Windows player: "+path);
    }
}
