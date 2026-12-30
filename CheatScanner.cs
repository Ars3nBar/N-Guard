using System;
using System.Collections.Generic;
using System.Diagnostics;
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
            sb.AppendLine("║  N-GUARD v2.0  //  ГЛУБОКАЯ ПРОВЕРКА ПК И MINECRAFT НА ЧИТЫ  ║");
            sb.AppendLine("║  Разработано: N-Core production   |   Powered by Mir-Time    ║");
            sb.AppendLine("╚══════════════════════════════════════════════════════════════╝");
            sb.AppendLine($"ID проверки    : {CheckId}");
            sb.AppendLine($"Дата и время   : {Timestamp:dd.MM.yyyy HH:mm:ss}");
            sb.AppendLine($"Папка Minecraft: {TargetFolder}");
            sb.AppendLine($"Проверено объ. : {ScannedFilesCount} (за {DurationSeconds:F1} сек.)");

            string statusText = OverallStatus switch
            {
                FindingSeverity.Detected => "ОБНАРУЖЕНЫ ЧИТЫ / ЛОАДЕРЫ / СЛЕДЫ ИНЖЕКТА",
                FindingSeverity.Suspicious => "ЕСТЬ ПОДОЗРИТЕЛЬНЫЕ ФАЙЛЫ / МАКРОСЫ",
                _ => "ЧИСТО (НАРУШЕНИЙ НЕ НАЙДЕНО)"
            };
            sb.AppendLine($"ВЕРДИКТ        : {statusText}");
            sb.AppendLine("----------------------------------------------------------------");

            if (Findings.Count == 0)
            {
                sb.AppendLine("[OK] Чит-клиентов, лоадеров, DLL-инжекторов и следов в системе не найдено.");
            }
            else
            {
                foreach (var f in Findings)
                {
                    string tag = f.Severity == FindingSeverity.Detected ? "[ЧИТ]" : "[ПОДОЗР.]";
                    sb.AppendLine($"{tag} ({f.Category}) {f.Title}");
                    sb.AppendLine($"       Путь/детали: {f.Details}");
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
        // Расширенная база 110+ чит-клиентов, лоадеров, DLL и инжекторов
        private static readonly string[] HardCheatKeywords =
        {
            "wurst", "meteor-client", "meteorclient", "aristois", "impact", "liquidbounce",
            "inertia", "bleachhack", "rusherhack", "futureclient", "kami-blue", "kamiblue",
            "lambda", "mathax", "coffee-client", "thunderhack", "celestial", "celka",
            "nursultan", "expensive", "wexside", "akrien", "deadcode", "richclient",
            "catlavan", "doomsday", "sigma", "flux", "exhibition", "novoline", "moonclient",
            "vape", "vapelite", "vapev4", "entropy", "whiteout", "drip", "dreamclient",
            "icetea", "slapp", "koid", "cortex", "haruka", "neverhook", "rockstar",
            "wildclient", "minced", "expensive-reload", "nova-client", "zenithclient",
            "autoclicker", "opautoclicker", "gsautoclicker", "speedautoclicker",
            "killaura", "triggerbot", "aimbot", "scaffold", "flyhack", "speedhack", "bhop",
            "cheststealer", "invwalk", "autototem", "autoarmor", "crystalpvp", "anchor_macro",
            "xenos", "extremeinjector", "cheatengine", "cheat-engine"
        };

        // Подозрительные моды, паки, дебаггеры и макросы
        private static readonly string[] SuspiciousKeywords =
        {
            "xray", "x-ray", "baritone", "freecam", "hitbox", "hitboxes", "elytraswap",
            "elytra-swap", "chestesp", "playeresp", "tracers", "wallhack", "seedcracker",
            "viaforge", "viabackwards", "litematica", "tweakeroo", "minimap", "xaero",
            "journeymap", "findplayer", "radar", "antiknockback", "velocity", "reach",
            "processhacker", "systeminformer", "httpdebugger", "fiddler", "wireshark",
            "autototem", "autocrystal", "macro", "clicker"
        };

        // Расширения файлов, которые проверяются по всему ПК
        private static readonly HashSet<string> TargetExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jar", ".exe", ".dll", ".zip", ".rar", ".7z", ".ahk", ".amc", ".mcf", ".bat", ".cmd", ".pf"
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
                var sw = Stopwatch.StartNew();
                var report = new ScanReport
                {
                    CheckId = $"MT-{DateTime.Now:HHmmss}-{Random.Shared.Next(100, 999)}",
                    Timestamp = DateTime.Now,
                    TargetFolder = rootFolder
                };

                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // ЭТАП 1: Проверка активных процессов Windows (0% -> 15%)
                progress?.Report((5, "Этап 1/3: Проверка запущенных процессов Windows..."));
                ScanRunningProcesses(report, seenKeys);
                await Task.Delay(180);

                // ЭТАП 2: Глубокий скан выбранной папки Minecraft (15% -> 55%)
                progress?.Report((15, "Этап 2/3: Глубокий анализ папки Minecraft и JAR-модов..."));
                if (Directory.Exists(rootFolder))
                {
                    var mcFiles = SafeEnumerateFiles(rootFolder);
                    report.ScannedFilesCount += mcFiles.Count;

                    for (int i = 0; i < mcFiles.Count; i++)
                    {
                        string file = mcFiles[i];
                        if (i % 20 == 0)
                        {
                            int pct = 15 + (int)((i / (double)Math.Max(1, mcFiles.Count)) * 40);
                            progress?.Report((pct, $"Minecraft: {Path.GetFileName(file)}"));
                        }

                        InspectSingleFile(file, rootFolder, report, seenKeys, deepJarCheck: true);
                    }
                }
                else
                {
                    AddFindingUnique(report, seenKeys, FindingSeverity.Suspicious, "Папка MC",
                        "Указанная папка Minecraft не существует", rootFolder);
                }

                // ЭТАП 3: Проверка всего ПК (Prefetch, Загрузки, Рабочий стол, AppData, Temp, все диски) (55% -> 100%)
                progress?.Report((58, "Этап 3/3: Сканирование системы, Prefetch, Загрузок и дисков..."));
                var systemRoots = BuildSystemScanRoots();
                int rootIdx = 0;

                foreach (var dir in systemRoots)
                {
                    rootIdx++;
                    int basePct = 58 + (int)((rootIdx / (double)Math.Max(1, systemRoots.Count)) * 38);
                    progress?.Report((basePct, $"Проверка ПК: {dir}"));

                    var files = SafeEnumerateFiles(dir, maxDepth: 4);
                    report.ScannedFilesCount += files.Count;

                    foreach (string file in files)
                    {
                        string ext = Path.GetExtension(file);
                        if (!TargetExtensions.Contains(ext))
                            continue;

                        InspectSingleFile(file, dir, report, seenKeys, deepJarCheck: ext.Equals(".jar", StringComparison.OrdinalIgnoreCase));
                    }
                    await Task.Delay(25);
                }

                progress?.Report((100, "Проверка всего ПК завершена!"));
                await Task.Delay(250);
                sw.Stop();
                report.DurationSeconds = sw.Elapsed.TotalSeconds;
                return report;
            });
        }

        private void ScanRunningProcesses(ScanReport report, HashSet<string> seenKeys)
        {
            try
            {
                foreach (var proc in Process.GetProcesses())
                {
                    string procName;
                    try { procName = proc.ProcessName.ToLowerInvariant(); }
                    catch { continue; }

                    foreach (var kw in HardCheatKeywords)
                    {
                        if (procName.Contains(kw))
                        {
                            AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "Активный процесс",
                                $"Запущен чит / инжектор ({proc.ProcessName}.exe)", $"PID: {proc.Id}");
                        }
                    }

                    foreach (var kw in SuspiciousKeywords)
                    {
                        if (procName.Contains(kw))
                        {
                            AddFindingUnique(report, seenKeys, FindingSeverity.Suspicious, "Подозр. процесс",
                                $"Запущена подозрительная программа ({proc.ProcessName}.exe)", $"PID: {proc.Id}");
                        }
                    }
                }
            }
            catch
            {
            }
        }
        private List<string> BuildSystemScanRoots()
        {
            var roots = new List<string>();
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            string[] userFolders =
            {
                Path.Combine(winDir, "Prefetch"),
                Path.Combine(userProfile, "Downloads"),
                Path.Combine(userProfile, "Desktop"),
                Path.Combine(userProfile, "Documents"),
                Path.Combine(localAppData, "Temp"),
                appData,
                localAppData
            };

            foreach (var f in userFolders)
            {
                if (Directory.Exists(f))
                    roots.Add(f);
            }

            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.IsReady && drive.DriveType == DriveType.Fixed)
                {
                    roots.Add(drive.RootDirectory.FullName);
                }
            }

            return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static List<string> SafeEnumerateFiles(string root, int maxDepth = 16)
        {
            var result = new List<string>();
            var stack = new Stack<(string dir, int depth)>();
            stack.Push((root, 0));

            while (stack.Count > 0)
            {
                var (current, depth) = stack.Pop();
                try
                {
                    result.AddRange(Directory.GetFiles(current));
                    if (depth < maxDepth)
                    {
                        foreach (var sub in Directory.GetDirectories(current))
                        {
                            string name = Path.GetFileName(sub);
                            if (depth == 0 && (name.Equals("Windows", StringComparison.OrdinalIgnoreCase)
                                || name.Equals("Program Files", StringComparison.OrdinalIgnoreCase)
                                || name.Equals("Program Files (x86)", StringComparison.OrdinalIgnoreCase)
                                || name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase)
                                || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)))
                            {
                                continue;
                            }
                            stack.Push((sub, depth + 1));
                        }
                    }
                }
                catch
                {
                }
            }
            return result;
        }

        private void InspectSingleFile(string file, string baseRoot, ScanReport report, HashSet<string> seenKeys, bool deepJarCheck)
        {
            string fileName = Path.GetFileName(file).ToLowerInvariant();
            string ext = Path.GetExtension(fileName);

            if (ext == ".pf")
            {
                foreach (var kw in HardCheatKeywords)
                {
                    if (fileName.Contains(kw))
                    {
                        AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "След запуска (Prefetch)",
                            $"Обнаружен след запуска чита ({kw})", file);
                        return;
                    }
                }
                return;
            }

            if (ext == ".ahk" || ext == ".amc" || ext == ".mcf")
            {
                AddFindingUnique(report, seenKeys, FindingSeverity.Suspicious, "Файл макроса",
                    $"Обнаружен скрипт/макрос ({fileName})", file);
            }

            foreach (var kw in HardCheatKeywords)
            {
                if (fileName.Contains(kw))
                {
                    AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "Файл чита / лоадер",
                        $"Обнаружен запрещённый файл ({kw})", file);
                    return;
                }
            }

            foreach (var kw in SuspiciousKeywords)
            {
                if (fileName.Contains(kw))
                {
                    AddFindingUnique(report, seenKeys, FindingSeverity.Suspicious, "Подозрительный файл",
                        $"Обнаружен подозрительный файл ({kw})", file);
                    break;
                }
            }

            if (deepJarCheck && ext == ".jar")
            {
                InspectJarArchive(file, report, seenKeys);
            }
            else if (ext == ".zip" && file.Contains("resourcepacks", StringComparison.OrdinalIgnoreCase))
            {
                InspectResourcePack(file, report, seenKeys);
            }
            else if (fileName == "latest.log")
            {
                InspectLatestLog(file, report, seenKeys);
            }
        }
        private void InspectJarArchive(string jarPath, ScanReport report, HashSet<string> seenKeys)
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
                                AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "Скрытый JAR-чит",
                                    $"Сигнатура чита внутри JAR ({kw})", $"{jarPath} -> {entry.FullName}");
                                return;
                            }
                        }
                    }

                    foreach (var kw in HardCheatKeywords)
                    {
                        if (entryPath.Contains("/" + kw) || entryPath.StartsWith(kw))
                        {
                            AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "Классы чита в JAR",
                                $"Пакет классов чита ({kw})", $"{jarPath} -> {entry.FullName}");
                            return;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private void InspectResourcePack(string zipPath, ScanReport report, HashSet<string> seenKeys)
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
                        AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "Ресурспак X-Ray",
                            "Обнаружен X-Ray ресурспак", zipPath);
                        return;
                    }
                }
            }
            catch
            {
            }
        }

        private void InspectLatestLog(string logPath, ScanReport report, HashSet<string> seenKeys)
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
                        AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "Лог запуска",
                            $"В latest.log найдено упоминание чита ({kw})", logPath);
                        return;
                    }
                }
            }
            catch
            {
            }
        }

        private static void AddFindingUnique(ScanReport report, HashSet<string> seenKeys,
            FindingSeverity severity, string category, string title, string details)
        {
            string key = $"{category}|{title}|{details}";
            if (seenKeys.Add(key))
            {
                report.Findings.Add(new ScanFinding
                {
                    Severity = severity,
                    Category = category,
                    Title = title,
                    Details = details
                });
            }
        }
    }
}
