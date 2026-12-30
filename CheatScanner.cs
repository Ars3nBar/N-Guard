using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NGuard
{
    public enum FindingSeverity
    {
        Clean,
        Suspicious,
        Detected
    }

    public class ScanFinding
    {
        public FindingSeverity Severity { get; set; }
        public string Category { get; set; } = "";
        public string Title { get; set; } = "";
        public string Details { get; set; } = "";
    }

    public class ScanReport
    {
        public string CheckId { get; set; } = "";
        public DateTime Timestamp { get; set; }
        public string TargetFolder { get; set; } = "";
        public int ScannedFilesCount { get; set; }
        public double DurationSeconds { get; set; }
        public List<ScanFinding> Findings { get; set; } = new();

        public FindingSeverity OverallStatus
        {
            get
            {
                if (Findings.Any(f => f.Severity == FindingSeverity.Detected))
                    return FindingSeverity.Detected;
                if (Findings.Any(f => f.Severity == FindingSeverity.Suspicious))
                    return FindingSeverity.Suspicious;
                return FindingSeverity.Clean;
            }
        }

        public string BuildTextReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("╔══════════════════════════════════════════════════════════════╗");
            sb.AppendLine("║  N-GUARD v2.0  //  СИСТЕМА ПРОВЕРКИ ИГРОКОВ НА ЧИТЫ          ║");
            sb.AppendLine("║  Разработано: N-Core production   |   Powered by Mir-Time    ║");
            sb.AppendLine("╚══════════════════════════════════════════════════════════════╝");
            sb.AppendLine($"ID проверки    : {CheckId}");
            sb.AppendLine($"Дата и время   : {Timestamp:dd.MM.yyyy HH:mm:ss}");
            sb.AppendLine($"Папка Minecraft: {TargetFolder}");
            sb.AppendLine($"Проверено файл.: {ScannedFilesCount} (за {DurationSeconds:F1} сек.)");

            string statusText = OverallStatus switch
            {
                FindingSeverity.Detected => "ОБНАРУЖЕНЫ ЧИТЫ / ЗАПРЕЩЁННЫЕ МОДЫ",
                FindingSeverity.Suspicious => "ЕСТЬ ПОДОЗРИТЕЛЬНЫЕ ФАЙЛЫ",
                _ => "ЧИСТО (НАРУШЕНИЙ НЕ НАЙДЕНО)"
            };
            sb.AppendLine($"ВЕРДИКТ        : {statusText}");
            sb.AppendLine("----------------------------------------------------------------");

            if (Findings.Count == 0)
            {
                sb.AppendLine("[OK] Запрещённых модификаций и следов чит-клиентов не обнаружено.");
            }
            else
            {
                foreach (var f in Findings)
                {
                    string tag = f.Severity == FindingSeverity.Detected ? "[ЧИТ]" : "[ПОДОЗР.]";
                    sb.AppendLine($"{tag} ({f.Category}) {f.Title}");
                    sb.AppendLine($"       Файл/детали: {f.Details}");
                }
            }

            sb.AppendLine("----------------------------------------------------------------");
            sb.AppendLine("Предназначено исключительно для проекта Mir-Time.");
            sb.AppendLine("© N-Core production. Использование на других проектах без");
            sb.AppendLine("участия и разрешения N-Core production запрещено.");
            sb.AppendLine("================================================================");
            return sb.ToString();
        }
    }

    public class CheatScanner
    {
        private static readonly string[] HardCheatKeywords =
        {
            "wurst", "meteor-client", "meteorclient", "aristois", "impact", "liquidbounce",
            "inertia", "bleachhack", "rusherhack", "futureclient", "kami-blue", "kamiblue",
            "lambda", "mathax", "coffee-client", "thunderhack", "celestial", "nursultan",
            "expensive", "wexside", "akrien", "deadcode", "richclient", "catlavan", "doomsday",
            "sigma", "flux", "exhibition", "novoline", "moonclient", "vape", "autoclicker",
            "killaura", "triggerbot", "aimbot", "scaffold", "flyhack", "speedhack", "bhop",
            "cheststealer", "invwalk", "autototem", "autoarmor", "crystalpvp", "anchor_macro"
        };

        private static readonly string[] SuspiciousKeywords =
        {
            "xray", "x-ray", "baritone", "freecam", "hitbox", "hitboxes", "elytraswap",
            "elytra-swap", "chestesp", "playeresp", "tracers", "wallhack", "seedcracker",
            "viaforge", "viabackwards", "litematica", "tweakeroo", "minimap", "xaero",
            "journeymap", "findplayer", "radar", "antiknockback", "velocity", "reach"
        };

        public static List<(string Label, string Path)> DetectMinecraftFolders()
        {
            var found = new List<(string Label, string Path)>();
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            var candidates = new (string Label, string Dir)[]
            {
                (".minecraft", Path.Combine(appData, ".minecraft")),
                ("TLauncher", Path.Combine(appData, ".tlauncher", "legacy", "Minecraft", "game")),
                ("Legacy", Path.Combine(appData, ".minecraft", "versions")),
                ("Prism", Path.Combine(appData, "PrismLauncher", "instances")),
                ("Modrinth", Path.Combine(appData, "ModrinthApp", "profiles")),
                ("NLauncher", Path.Combine(userProfile, "NLauncher"))
            };

            foreach (var c in candidates)
            {
                if (Directory.Exists(c.Dir))
                    found.Add((c.Label, c.Dir));
            }
            return found;
        }
        public async Task<ScanReport> ScanAsync(string rootFolder, IProgress<(int percent, string status)> progress)
        {
            return await Task.Run(async () =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var report = new ScanReport
                {
                    CheckId = $"MT-{DateTime.Now:HHmmss}-{Random.Shared.Next(100, 999)}",
                    Timestamp = DateTime.Now,
                    TargetFolder = rootFolder
                };

                if (!Directory.Exists(rootFolder))
                {
                    report.Findings.Add(new ScanFinding
                    {
                        Severity = FindingSeverity.Suspicious,
                        Category = "Директория",
                        Title = "Указанная папка Minecraft не найдена",
                        Details = rootFolder
                    });
                    return report;
                }

                progress?.Report((5, "Индексация файлов в папке Minecraft..."));
                await Task.Delay(250);

                var allFiles = new List<string>();
                try
                {
                    allFiles = Directory.EnumerateFiles(rootFolder, "*.*", SearchOption.AllDirectories).ToList();
                }
                catch (Exception ex)
                {
                    report.Findings.Add(new ScanFinding
                    {
                        Severity = FindingSeverity.Suspicious,
                        Category = "Доступ",
                        Title = "Некоторые подпапки защищены от чтения",
                        Details = ex.Message
                    });
                }

                report.ScannedFilesCount = allFiles.Count;
                int total = Math.Max(1, allFiles.Count);

                for (int i = 0; i < allFiles.Count; i++)
                {
                    string file = allFiles[i];
                    if (i % 15 == 0)
                    {
                        int pct = 10 + (int)((i / (double)total) * 85);
                        progress?.Report((pct, $"Сканирование: {Path.GetFileName(file)}"));
                        await Task.Delay(8);
                    }

                    string fileName = Path.GetFileName(file).ToLowerInvariant();
                    string ext = Path.GetExtension(fileName);
                    string relPath = Path.GetRelativePath(rootFolder, file);

                    CheckFileName(fileName, relPath, report);

                    if (ext == ".jar")
                    {
                        InspectJarArchive(file, relPath, report);
                    }
                    else if (ext == ".zip" && relPath.Contains("resourcepacks", StringComparison.OrdinalIgnoreCase))
                    {
                        InspectResourcePack(file, relPath, report);
                    }
                    else if (fileName == "latest.log")
                    {
                        InspectLatestLog(file, relPath, report);
                    }
                }

                progress?.Report((100, "Анализ завершён. Формирование вердикта Mir-Time..."));
                await Task.Delay(350);
                sw.Stop();
                report.DurationSeconds = sw.Elapsed.TotalSeconds;
                return report;
            });
        }

        private void CheckFileName(string lowerName, string relPath, ScanReport report)
        {
            foreach (var kw in HardCheatKeywords)
            {
                if (lowerName.Contains(kw))
                {
                    report.Findings.Add(new ScanFinding
                    {
                        Severity = FindingSeverity.Detected,
                        Category = "Имя файла",
                        Title = $"Запрещённый клиент/мод ({kw})",
                        Details = relPath
                    });
                    return;
                }
            }

            foreach (var kw in SuspiciousKeywords)
            {
                if (lowerName.Contains(kw))
                {
                    report.Findings.Add(new ScanFinding
                    {
                        Severity = FindingSeverity.Suspicious,
                        Category = "Подозр. файл",
                        Title = $"Подозрительная модификация ({kw})",
                        Details = relPath
                    });
                    return;
                }
            }
        }

        private void InspectJarArchive(string jarPath, string relPath, ScanReport report)
        {
            try
            {
                using var fs = new FileStream(jarPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var archive = new ZipArchive(fs, ZipArchiveMode.Read);

                foreach (var entry in archive.Entries)
                {
                    string entryPath = entry.FullName.ToLowerInvariant();

                    if (entryPath.EndsWith("fabric.mod.json") || entryPath.EndsWith("mods.toml") || entryPath.EndsWith("mcmod.info"))
                    {
                        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                        string content = reader.ReadToEnd().ToLowerInvariant();

                        foreach (var kw in HardCheatKeywords)
                        {
                            if (content.Contains(kw))
                            {
                                report.Findings.Add(new ScanFinding
                                {
                                    Severity = FindingSeverity.Detected,
                                    Category = "Скрытый JAR-чит",
                                    Title = $"Сигнатура чита внутри JAR ({kw})",
                                    Details = $"{relPath} -> {entry.FullName}"
                                });
                                return;
                            }
                        }

                        foreach (var kw in SuspiciousKeywords)
                        {
                            if (content.Contains(kw))
                            {
                                report.Findings.Add(new ScanFinding
                                {
                                    Severity = FindingSeverity.Suspicious,
                                    Category = "JAR-модуль",
                                    Title = $"Подозрительный модуль внутри JAR ({kw})",
                                    Details = $"{relPath} -> {entry.FullName}"
                                });
                                return;
                            }
                        }
                    }

                    foreach (var kw in HardCheatKeywords)
                    {
                        if (entryPath.Contains("/" + kw) || entryPath.StartsWith(kw))
                        {
                            report.Findings.Add(new ScanFinding
                            {
                                Severity = FindingSeverity.Detected,
                                Category = "Классы чита",
                                Title = $"Пакет классов чита ({kw})",
                                Details = $"{relPath} -> {entry.FullName}"
                            });
                            return;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private void InspectResourcePack(string zipPath, string relPath, ScanReport report)
        {
            try
            {
                using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var archive = new ZipArchive(fs, ZipArchiveMode.Read);

                foreach (var entry in archive.Entries)
                {
                    string name = entry.FullName.ToLowerInvariant();
                    if (name.Contains("xray") || name.Contains("x-ray") || name.Contains("transparent_stone"))
                    {
                        report.Findings.Add(new ScanFinding
                        {
                            Severity = FindingSeverity.Detected,
                            Category = "Ресурспак",
                            Title = "Обнаружен X-Ray ресурспак",
                            Details = relPath
                        });
                        return;
                    }
                }
            }
            catch
            {
            }
        }

        private void InspectLatestLog(string logPath, string relPath, ScanReport report)
        {
            try
            {
                using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs, Encoding.UTF8);
                string text = reader.ReadToEnd().ToLowerInvariant();

                foreach (var kw in HardCheatKeywords)
                {
                    if (text.Contains(kw))
                    {
                        report.Findings.Add(new ScanFinding
                        {
                            Severity = FindingSeverity.Detected,
                            Category = "Лог (latest.log)",
                            Title = $"В логе запуска найден чит ({kw})",
                            Details = relPath
                        });
                        return;
                    }
                }
            }
            catch
            {
            }
        }
    }
}
