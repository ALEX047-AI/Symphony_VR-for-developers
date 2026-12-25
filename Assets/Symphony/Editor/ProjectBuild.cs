using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SymphonyVR.EditorTools
{
    /// <summary>Сборка Windows и Android. В batch mode код выхода отражает фактический результат BuildPipeline.</summary>
    public static class ProjectBuild
    {
        [MenuItem("Symphony/Собрать Windows", priority = 40)]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, "Builds/Windows/SymphonyVR.exe");

        [MenuItem("Symphony/Собрать APK для Quest", priority = 41)]
        public static void BuildQuest() => Build(BuildTarget.Android, BuildTargetGroup.Android, "Builds/Quest/SymphonyVR.apk");

        private static void Build(BuildTarget target, BuildTargetGroup group, string output)
        {
            bool ok = false;
            try { ok = TryBuild(target, group, output); }
            catch (Exception ex) { Debug.LogException(ex); }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Номер коммита попадает в отчёт испытаний. Файл не хранится в Git; без Git сборка продолжается.</summary>
        private static void StampCommit()
        {
            string commit = "";
            try
            {
                string Git(string arguments)
                {
                    using (var git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", arguments) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true }))
                    {
                        string output = git.StandardOutput.ReadToEnd().Trim();
                        git.WaitForExit();
                        return git.ExitCode == 0 ? output : "";
                    }
                }
                commit = Git("rev-parse --short=12 HEAD");
                if (commit.Length > 0 && Git("status --porcelain -- Assets Packages ProjectSettings").Length > 0) commit += " с незакоммиченными правками";
            }
            catch (System.ComponentModel.Win32Exception) { }
            File.WriteAllText("Assets/Symphony/Resources/commit.txt", commit.Length > 0 ? commit : "неизвестен");
            AssetDatabase.ImportAsset("Assets/Symphony/Resources/commit.txt");
        }

        private static bool TryBuild(BuildTarget target, BuildTargetGroup group, string output)
        {
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
            {
                Debug.LogError("В редакторе не установлен модуль сборки для " + target + ". Добавьте его в Unity Hub.");
                return false;
            }
            ProjectSetup.SetupAll();
            StampCommit();
            var problems = ProjectSetup.Validate();
            if (problems.Count > 0) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath }, locationPathName = output, target = target, targetGroup = group, options = BuildOptions.None
            });
            BuildSummary summary = report.summary;
            bool ok = summary.result == BuildResult.Succeeded && File.Exists(output);
            Debug.Log("Symphony: сборка " + target + " — " + summary.result + ", ошибок " + summary.totalErrors + ", размер " + summary.totalSize / (1024 * 1024) + " МБ, время " + summary.totalTime);
            return ok;
        }
    }
}
