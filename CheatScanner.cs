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
            sb.AppendLine("║  N-GUARD v2.1  //  ГЛУБОКАЯ ПРОВЕРКА ПК И MINECRAFT НА ЧИТЫ  ║");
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
        // Уникальные названия чит-клиентов и лоадеров (без общих английских слов вроде drip/lambda/entropy)
        private static readonly string[] HardCheatKeywords =
        {
            "wurst", "meteor-client", "meteorclient", "aristois", "liquidbounce",
            "bleachhack", "rusherhack", "futureclient", "kami-blue", "kamiblue",
            "mathax", "coffee-client", "thunderhack", "celestial", "celka",
            "nursultan", "expensive", "wexside", "akrien", "deadcode", "richclient",
            "catlavan", "doomsday", "novoline", "moonclient",
            "vapelite", "vapev4", "whiteout", "dreamclient",
            "neverhook", "rockstarclient", "wildclient", "minced", "zenithclient",
            "autoclicker", "opautoclicker", "gsautoclicker", "speedautoclicker",
            "killaura", "triggerbot", "aimbot", "flyhack", "speedhack",
            "cheststealer", "invwalk", "autototem", "autoarmor", "crystalpvp", "anchor_macro",
            "xenos", "extremeinjector", "cheatengine", "cheat-engine"
        };

        // Строгие сигнатуры пакетов и Mod ID внутри .jar (исключает ложные срабатывания на Sodium/Iris/Minecraft)
        private static readonly string[] StrictJarSignatures =
        {
            "net/wurstclient/", "meteordevelopment/meteorclient/", "me/zeroeightsix/kami/",
            "net/ccbluex/liquidbounce/", "dev/aristois/", "com/rusherhack/",
            "bleachhack/", "thunder/hack/", "baritone/api/", "cabaletta/baritone/",
            "\"id\": \"wurst\"", "\"id\": \"meteor-client\"", "\"id\": \"aristois\"",
            "\"id\": \"baritone\"", "\"id\": \"bleachhack\"", "\"id\": \"thunderhack\"",
            "\"id\": \"seedcracker\"", "\"id\": \"freecam\"", "\"id\": \"hitboxes\"",
            "modid=\"wurst\"", "modid=\"meteorclient\"", "modid=\"baritone\""
        };

        // Подозрительные моды и утилиты
        private static readonly string[] SuspiciousKeywords =
        {
            "xray", "x-ray", "baritone", "freecam", "hitboxes", "elytraswap",
            "elytra-swap", "chestesp", "playeresp", "wallhack", "seedcracker",
            "processhacker", "systeminformer", "httpdebugger"
        };

        // Системные и технические подпапки Minecraft, которые не нужно сканировать (убирает 100% мусора)
        private static readonly HashSet<string> IgnoredFolderNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "libraries", "assets", "runtime", "runtimes", "starter", ".fabric",
            "cache", "caches", "natives", "shaderpacks", "screenshots", "saves"
        };

        private static readonly HashSet<string> TargetExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jar", ".exe", ".dll", ".zip", ".rar", ".7z", ".ahk", ".amc", ".mcf", ".pf"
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

                // ЭТАП 1: Проверка запущенных процессов Windows
                progress?.Report((5, "Этап 1/3: Проверка активных процессов Windows..."));
                ScanRunningProcesses(report, seenKeys);
                await Task.Delay(150);

                // ЭТАП 2: Проверка выбранной папки Minecraft (только mods, versions, resourcepacks, logs)
                progress?.Report((15, "Этап 2/3: Анализ модов, сборок и логов Minecraft..."));
                if (Directory.Exists(rootFolder))
                {
                    var mcFiles = SafeEnumerateFiles(rootFolder, maxDepth: 6);
                    report.ScannedFilesCount += mcFiles.Count;

                    for (int i = 0; i < mcFiles.Count; i++)
                    {
                        string file = mcFiles[i];
                        if (i % 15 == 0)
                        {
                            int pct = 15 + (int)((i / (double)Math.Max(1, mcFiles.Count)) * 40);
                            progress?.Report((pct, $"Minecraft: {Path.GetFileName(file)}"));
                        }

                        InspectSingleFile(file, report, seenKeys, isMinecraftFolder: true);
                    }
                }
                else
                {
                    AddFindingUnique(report, seenKeys, FindingSeverity.Suspicious, "Папка MC",
                        "Указанная папка Minecraft не существует", rootFolder);
                }

                // ЭТАП 3: Проверка ПК (Prefetch, Загрузки, Рабочий стол, AppData, Temp, диски)
                progress?.Report((58, "Этап 3/3: Сканирование Prefetch, Загрузок и локальных дисков..."));
                var systemRoots = BuildSystemScanRoots();
                int rootIdx = 0;

                foreach (var dir in systemRoots)
                {
                    rootIdx++;
                    int basePct = 58 + (int)((rootIdx / (double)Math.Max(1, systemRoots.Count)) * 38);
                    progress?.Report((basePct, $"Проверка ПК: {dir}"));

                    var files = SafeEnumerateFiles(dir, maxDepth: 3);
                    report.ScannedFilesCount += files.Count;

                    foreach (string file in files)
                    {
                        string ext = Path.GetExtension(file);
                        if (!TargetExtensions.Contains(ext))
                            continue;

                        InspectSingleFile(file, report, seenKeys, isMinecraftFolder: false);
                    }
                    await Task.Delay(20);
                }

                progress?.Report((100, "Проверка завершена!"));
                await Task.Delay(200);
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

        private static List<string> SafeEnumerateFiles(string root, int maxDepth = 6)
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
                            if (IgnoredFolderNames.Contains(name))
                                continue;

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
        private void InspectSingleFile(string file, ScanReport report, HashSet<string> seenKeys, bool isMinecraftFolder)
        {
            string fileName = Path.GetFileName(file).ToLowerInvariant();
            string ext = Path.GetExtension(fileName);

            // 1. Проверка Prefetch-следов удалённых читов
            if (ext == ".pf")
            {
                foreach (var kw in HardCheatKeywords)
                {
                    if (fileName.Contains(kw))
                    {
                        AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "След запуска (Prefetch)",
                            $"След запуска чита ({kw})", file);
                        return;
                    }
                }
                return;
            }

            // 2. Проверка игровых макросов (.ahk, .amc, .mcf)
            if (ext == ".ahk" || ext == ".amc" || ext == ".mcf")
            {
                AddFindingUnique(report, seenKeys, FindingSeverity.Suspicious, "Файл макроса",
                    $"Обнаружен скрипт/макрос ({fileName})", file);
            }

            // 3. Проверка имени файла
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

            // 4. Глубокая проверка JAR только в папке mods или на ПК (строгие сигнатуры пакетов/ID модов)
            if (ext == ".jar" && (!isMinecraftFolder || file.Contains("mods", StringComparison.OrdinalIgnoreCase)))
            {
                InspectJarArchive(file, report, seenKeys);
            }
            // 5. Проверка ресурспаков на X-Ray
            else if (ext == ".zip" && file.Contains("resourcepacks", StringComparison.OrdinalIgnoreCase))
            {
                InspectResourcePack(file, report, seenKeys);
            }
            // 6. Проверка свежего лога запуска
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

                    foreach (var sig in StrictJarSignatures)
                    {
                        if (entryPath.StartsWith(sig))
                        {
                            AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "Скрытый JAR-чит",
                                $"Обнаружен пакет чита ({sig})", $"{jarPath} -> {entry.FullName}");
                            return;
                        }
                    }

                    if (entryPath.EndsWith("fabric.mod.json") || entryPath.EndsWith("mods.toml") || entryPath.EndsWith("mcmod.info"))
                    {
                        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                        string content = reader.ReadToEnd().ToLowerInvariant();

                        foreach (var sig in StrictJarSignatures)
                        {
                            if (content.Contains(sig))
                            {
                                AddFindingUnique(report, seenKeys, FindingSeverity.Detected, "Скрытый JAR-чит",
                                    $"Обнаружен запрещённый Mod ID ({sig})", jarPath);
                                return;
                            }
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

                // В latest.log ищем только явные маркеры чит-клиентов, исключая небесные шейдеры Iris
                string[] logCheats = { "wurst", "meteor-client", "aristois", "liquidbounce", "nursultan", "expensive", "wexside", "doomsday", "baritone" };
                foreach (var kw in logCheats)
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
