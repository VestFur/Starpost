using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace Starpost {
    public sealed class LegacyMsiEntry {
        public string ProductCode;
        public string DisplayName;
        public string DisplayVersion;
        public string UninstallString;
        public string Scope;
    }

    public sealed class LegacyProcessSnapshot {
        public int ProcessId;
        public string ExecutablePath;
        public bool PathKnown;
    }

    // 注册表 Uninstall 子键的原始读取结果；仅用于纯逻辑测试。
    internal sealed class UninstallRecord {
        public string KeyName;
        public string Scope;
        public string DisplayName;
        public string DisplayVersion;
        public string UninstallString;
        public bool WindowsInstaller;
    }

    public sealed class LegacyEnvironmentReport {
        public bool PackagedMode;
        public readonly List<LegacyMsiEntry> LegacyMsi = new List<LegacyMsiEntry>();
        public readonly List<LegacyProcessSnapshot> ForeignProcesses = new List<LegacyProcessSnapshot>();
        public readonly List<LegacyProcessSnapshot> UnknownPathProcesses = new List<LegacyProcessSnapshot>();
        public bool MustBlock {
            get { return PackagedMode && (LegacyMsi.Count > 0 || ForeignProcesses.Count > 0 || UnknownPathProcesses.Count > 0); }
        }
    }

    // 打包模式下对旧 MSI 安装与传统 exe 进程的只读检测。这里只读注册表和进程信息，
    // 不结束进程、不卸载、不迁移、不删除任何文件；后续步骤全部由用户手动完成。
    public static class LegacyEnvironment {
        internal const string UninstallPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        public const string LegacyMsiGameFolderName = "StarpostLocalFiles330";

        internal static bool IsStarpostProductName(string displayName) {
            if (String.IsNullOrEmpty(displayName)) return false;
            string name = displayName.Trim();
            return name.IndexOf("Starpost", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("群星驿站", StringComparison.Ordinal) >= 0;
        }

        // 只有 Starpost/群星驿站 的 MSI 注册项才算旧 MSI 安装。WindowsInstaller=1 或命令行调用 msiexec。
        internal static bool LooksLikeLegacyMsi(UninstallRecord record) {
            if (record == null || !IsStarpostProductName(record.DisplayName)) return false;
            if (record.WindowsInstaller) return true;
            string command = record.UninstallString ?? "";
            return command.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static List<LegacyMsiEntry> SelectLegacyMsi(IEnumerable<UninstallRecord> records) {
            List<LegacyMsiEntry> result = new List<LegacyMsiEntry>();
            if (records == null) return result;
            foreach (UninstallRecord record in records) {
                if (!LooksLikeLegacyMsi(record)) continue;
                LegacyMsiEntry entry = new LegacyMsiEntry();
                entry.ProductCode = record.KeyName;
                entry.DisplayName = record.DisplayName;
                entry.DisplayVersion = record.DisplayVersion;
                entry.UninstallString = record.UninstallString;
                entry.Scope = record.Scope;
                result.Add(entry);
            }
            return result;
        }

        internal static bool IsWindowsAppsPath(string path) {
            if (String.IsNullOrWhiteSpace(path)) return false;
            try {
                string full = Path.GetFullPath(path).TrimEnd('\\', '/');
                return full.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0;
            } catch { return false; }
        }

        // 进程是 Starpost 但不在 WindowsApps 下 → 旧版外部进程；路径读不到 → 保守列入待确认提示。
        internal static void ClassifyProcesses(LegacyEnvironmentReport report, IEnumerable<LegacyProcessSnapshot> snapshots, int currentProcessId) {
            if (report == null || !report.PackagedMode || snapshots == null) return;
            foreach (LegacyProcessSnapshot snapshot in snapshots) {
                if (snapshot == null || snapshot.ProcessId == currentProcessId) continue;
                if (snapshot.PathKnown && IsWindowsAppsPath(snapshot.ExecutablePath)) continue;
                if (!snapshot.PathKnown || String.IsNullOrEmpty(snapshot.ExecutablePath)) report.UnknownPathProcesses.Add(snapshot);
                else report.ForeignProcesses.Add(snapshot);
            }
        }

        // 纯逻辑分类：非打包模式不列出任何提示，确保旧 MSI/便携运行不受影响。
        internal static LegacyEnvironmentReport Classify(bool packaged, IEnumerable<LegacyMsiEntry> msiEntries, IEnumerable<LegacyProcessSnapshot> processes, int currentProcessId) {
            LegacyEnvironmentReport report = new LegacyEnvironmentReport();
            report.PackagedMode = packaged;
            if (!packaged) return report;
            if (msiEntries != null) {
                foreach (LegacyMsiEntry entry in msiEntries) if (entry != null) report.LegacyMsi.Add(entry);
            }
            ClassifyProcesses(report, processes, currentProcessId);
            return report;
        }

        internal static List<UninstallRecord> ReadUninstallRecords() {
            List<UninstallRecord> records = new List<UninstallRecord>();
            CollectUninstall(records, Registry.CurrentUser, "HKCU");
            CollectUninstallView(records, RegistryView.Registry64, "HKLM");
            CollectUninstallView(records, RegistryView.Registry32, "HKLM 32-bit");
            return records;
        }

        static void CollectUninstallView(List<UninstallRecord> records, RegistryView view, string scope) {
            try {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view)) CollectUninstall(records, baseKey, scope);
            } catch { }
        }

        static void CollectUninstall(List<UninstallRecord> records, RegistryKey root, string scope) {
            try {
                using (RegistryKey uninstall = root.OpenSubKey(UninstallPath)) {
                    if (uninstall == null) return;
                    string[] names;
                    try { names = uninstall.GetSubKeyNames(); } catch { return; }
                    foreach (string name in names) {
                        try {
                            using (RegistryKey item = uninstall.OpenSubKey(name)) {
                                if (item == null) continue;
                                string display = item.GetValue("DisplayName") as string;
                                if (!IsStarpostProductName(display)) continue;
                                UninstallRecord record = new UninstallRecord();
                                record.KeyName = name;
                                record.Scope = scope;
                                record.DisplayName = display;
                                record.DisplayVersion = item.GetValue("DisplayVersion") as string;
                                record.UninstallString = item.GetValue("UninstallString") as string;
                                object flag = item.GetValue("WindowsInstaller");
                                if (flag is int) record.WindowsInstaller = (int)flag != 0;
                                else if (flag != null) { try { record.WindowsInstaller = Convert.ToInt32(flag) != 0; } catch { } }
                                records.Add(record);
                            }
                        } catch { }
                    }
                }
            } catch { }
        }

        public static List<LegacyMsiEntry> ReadLegacyMsiEntries() {
            return SelectLegacyMsi(ReadUninstallRecords());
        }

        internal static List<LegacyProcessSnapshot> ReadRunningStarpostProcesses() {
            List<LegacyProcessSnapshot> list = new List<LegacyProcessSnapshot>();
            Process[] running;
            try { running = Process.GetProcessesByName("Starpost"); } catch { return list; }
            foreach (Process process in running) {
                try {
                    LegacyProcessSnapshot snapshot = new LegacyProcessSnapshot();
                    snapshot.ProcessId = process.Id;
                    try {
                        string file = process.MainModule.FileName;
                        if (!String.IsNullOrEmpty(file)) { snapshot.ExecutablePath = file; snapshot.PathKnown = true; }
                    } catch { snapshot.PathKnown = false; }
                    list.Add(snapshot);
                } catch { } finally { try { process.Dispose(); } catch { } }
            }
            return list;
        }

        // 只在打包模式执行实际检测；非打包模式直接返回空报告，不读 ARP、不枚举进程。
        public static LegacyEnvironmentReport Detect() {
            LegacyEnvironmentReport report = new LegacyEnvironmentReport();
            report.PackagedMode = RuntimeMode.IsPackaged;
            if (!report.PackagedMode) return report;
            try { report.LegacyMsi.AddRange(ReadLegacyMsiEntries()); } catch { }
            try {
                int currentId = 0;
                try { using (Process current = Process.GetCurrentProcess()) currentId = current.Id; } catch { }
                ClassifyProcesses(report, ReadRunningStarpostProcesses(), currentId);
            } catch { }
            return report;
        }

        public static string BlockingMessage(LegacyEnvironmentReport report) {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("检测到与 MSIX 版并存的旧版群星驿站（Starpost）环境，已阻止本次启动，避免两个版本同时使用同一份数据。");
            sb.AppendLine();
            if (report != null && report.LegacyMsi.Count > 0) {
                sb.AppendLine("已安装的旧版 MSI：");
                foreach (LegacyMsiEntry entry in report.LegacyMsi) {
                    sb.Append("  · ").Append(String.IsNullOrEmpty(entry.DisplayName) ? "Starpost" : entry.DisplayName);
                    if (!String.IsNullOrEmpty(entry.DisplayVersion)) sb.Append(" ").Append(entry.DisplayVersion);
                    sb.Append("（").Append(String.IsNullOrEmpty(entry.Scope) ? "位置未知" : entry.Scope).Append("，产品代码 ").Append(String.IsNullOrEmpty(entry.ProductCode) ? "未知" : entry.ProductCode).AppendLine("）");
                }
                sb.AppendLine();
            }
            if (report != null && (report.ForeignProcesses.Count > 0 || report.UnknownPathProcesses.Count > 0)) {
                sb.AppendLine("正在运行的旧版群星驿站进程：");
                foreach (LegacyProcessSnapshot process in report.ForeignProcesses) {
                    sb.Append("  · PID ").Append(process.ProcessId).Append("：").AppendLine(String.IsNullOrEmpty(process.ExecutablePath) ? "（路径未知）" : process.ExecutablePath);
                }
                foreach (LegacyProcessSnapshot process in report.UnknownPathProcesses) {
                    sb.Append("  · PID ").Append(process.ProcessId).AppendLine("（无法读取程序路径，按旧版进程保守处理）");
                }
                sb.AppendLine();
            }
            sb.AppendLine("请按以下步骤手动处理；本应用不会结束旧进程、卸载旧版，也不会改动或删除任何旧数据：");
            sb.AppendLine("1. 备份旧数据：先完全退出旧版，再复制旧数据目录（旧 MSI 默认是 " + InstallerDefaults.LegacyMsiDefaultGameFolder() + "，曾自定义时以实际为准），并另行备份启动器设置。");
            sb.AppendLine("2. 退出正在运行的旧版群星驿站（包括通知区域里的托盘图标）。");
            sb.AppendLine("3. 手动卸载旧 MSI：在 Windows 设置 → 应用 → 已安装的应用（或控制面板 → 程序和功能）中选择旧版群星驿站并卸载。");
            sb.AppendLine("4. 从 App Installer 安装 MSIX 版：在 App Installer 中打开 Starpost 的 .appinstaller 或 .msix，安装完成后重新启动。");
            sb.AppendLine("5. 手动迁移数据：确认备份完整后，将旧数据复制到新目录，再在「设置 → 数据」中选择并核对。MSIX 版默认数据根是 " + InstallerDefaults.PackagedDefaultGameFolder() + "；应用不会静默迁移或删除旧 MSI 数据。");
            return sb.ToString();
        }
    }
}
