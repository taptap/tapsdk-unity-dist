using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEngine;

namespace TapSDK.Core.Mobile.Editor
{
    /// <summary>
    /// Ensures the TapSDK Android OSS Maven repository is present in the generated
    /// settings.gradle(.kts) dependencyResolutionManagement block so Unity 2021.3+
    /// projects using PREFER_SETTINGS or FAIL_ON_PROJECT_REPOS can resolve TapSDK AARs.
    /// </summary>
    public class TapCoreAndroidPostGenerateGradleProject : IPostGenerateGradleAndroidProject
    {
        internal const string TapSdkOssMavenUrl = "https://tapsdk-files.tapimg.com/android/maven";

        private static readonly Regex DependencyResolutionManagementRegex =
            new Regex(@"dependencyResolutionManagement\s*\{", RegexOptions.Compiled);

        private static readonly Regex RepositoriesRegex =
            new Regex(@"repositories\s*\{", RegexOptions.Compiled);

        public int callbackOrder => -50;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string gradleRoot = GetGradleRoot(path);
            if (string.IsNullOrEmpty(gradleRoot))
            {
                return;
            }

            string[] candidates =
            {
                Path.Combine(gradleRoot, "settings.gradle"),
                Path.Combine(gradleRoot, "settings.gradle.kts"),
            };

            foreach (string settingsPath in candidates)
            {
                if (!File.Exists(settingsPath))
                {
                    continue;
                }

                bool isKotlinDsl = settingsPath.EndsWith(".kts", StringComparison.OrdinalIgnoreCase);
                string original = File.ReadAllText(settingsPath);
                string updated = EnsureOssMavenRepositoryInSettings(original, isKotlinDsl);
                if (!string.Equals(updated, original, StringComparison.Ordinal))
                {
                    File.WriteAllText(settingsPath, updated, new UTF8Encoding(false));
                    Debug.Log($"[TapSDK][Core] Injected TapSDK OSS Maven repository into {Path.GetFileName(settingsPath)}.");
                }
            }
        }

        internal static string EnsureOssMavenRepositoryInSettings(string content, bool isKotlinDsl)
        {
            if (string.IsNullOrEmpty(content))
            {
                return content;
            }

            Match drmMatch = DependencyResolutionManagementRegex.Match(content);
            if (!drmMatch.Success)
            {
                return content;
            }

            int drmOpenBrace = drmMatch.Index + drmMatch.Length - 1;
            int drmCloseBrace = FindMatchingBrace(content, drmOpenBrace);
            if (drmCloseBrace < 0)
            {
                return content;
            }

            string drmBlock = content.Substring(drmOpenBrace, drmCloseBrace - drmOpenBrace + 1);
            if (drmBlock.IndexOf(TapSdkOssMavenUrl, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return content;
            }

            string newLine = content.Contains("\r\n") ? "\r\n" : "\n";
            string mavenEntry = isKotlinDsl
                ? $"maven {{ url = uri(\"{TapSdkOssMavenUrl}\") }}"
                : $"maven {{ url \"{TapSdkOssMavenUrl}\" }}";

            Match reposMatch = RepositoriesRegex.Match(content, drmOpenBrace + 1, drmCloseBrace - drmOpenBrace - 1);
            if (reposMatch.Success)
            {
                int insertPos = reposMatch.Index + reposMatch.Length;
                string injection = $"{newLine}        {mavenEntry}";
                return content.Insert(insertPos, injection);
            }

            string repositoriesBlock =
                $"    repositories {{{newLine}" +
                $"        {mavenEntry}{newLine}" +
                $"    }}{newLine}";
            return content.Insert(drmCloseBrace, repositoriesBlock);
        }

        private static int FindMatchingBrace(string text, int openBraceIndex)
        {
            int depth = 0;
            bool inSingleQuote = false;
            bool inDoubleQuote = false;
            bool inLineComment = false;
            bool inBlockComment = false;

            for (int i = openBraceIndex; i < text.Length; i++)
            {
                char c = text[i];
                char next = i + 1 < text.Length ? text[i + 1] : '\0';

                if (inLineComment)
                {
                    if (c == '\n')
                    {
                        inLineComment = false;
                    }
                    continue;
                }

                if (inBlockComment)
                {
                    if (c == '*' && next == '/')
                    {
                        inBlockComment = false;
                        i++;
                    }
                    continue;
                }

                if (inSingleQuote)
                {
                    if (c == '\\')
                    {
                        i++;
                    }
                    else if (c == '\'')
                    {
                        inSingleQuote = false;
                    }
                    continue;
                }

                if (inDoubleQuote)
                {
                    if (c == '\\')
                    {
                        i++;
                    }
                    else if (c == '"')
                    {
                        inDoubleQuote = false;
                    }
                    continue;
                }

                if (c == '/' && next == '/')
                {
                    inLineComment = true;
                    i++;
                    continue;
                }

                if (c == '/' && next == '*')
                {
                    inBlockComment = true;
                    i++;
                    continue;
                }

                if (c == '\'')
                {
                    inSingleQuote = true;
                    continue;
                }

                if (c == '"')
                {
                    inDoubleQuote = true;
                    continue;
                }

                if (c == '{')
                {
                    depth++;
                }
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        private static string GetGradleRoot(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            if (HasSettingsGradle(path))
            {
                return path;
            }

            DirectoryInfo directory = new DirectoryInfo(path);
            DirectoryInfo parent = directory.Parent;
            if (parent != null && HasSettingsGradle(parent.FullName))
            {
                return parent.FullName;
            }

            return null;
        }

        private static bool HasSettingsGradle(string dir)
        {
            return File.Exists(Path.Combine(dir, "settings.gradle"))
                || File.Exists(Path.Combine(dir, "settings.gradle.kts"));
        }
    }
}
