using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Starpost {
    // 运行时宿主形态：由 Windows 包身份 API 判定，不解析安装路径、命令行或环境变量。
    public enum RuntimePackageState {
        Unpackaged = 0,
        Packaged = 1,
        Unknown = 2
    }

    // 进程内唯一的运行时模式入口。判定依据 GetCurrentPackageFullName：
    //   ERROR_SUCCESS(0)             成功，进程持有包身份；
    //   ERROR_INSUFFICIENT_BUFFER(122) 空缓冲区探测时打包进程的正常结果，同样表示持有包身份；
    //   APPMODEL_ERROR_NO_PACKAGE(15700，0x3D54；旧资料也写作 157) 进程没有包身份（MSI / 便携版）；
    //   其他返回值或 API 异常 → Unknown，由调用方保守处理。判定结果缓存，测试可通过仅程序集内可见的开关覆盖。
    public static class RuntimeMode {
        public const int ErrorSuccess = 0;
        public const int ErrorInsufficientBuffer = 122;
        // winerror.h: APPMODEL_ERROR_NO_PACKAGE = 15700 (0x3D54)。本机非打包进程实测 GetCurrentPackageFullName 即返回 15700。
        // 旧任务说明曾写作 157，此值一并按“无包身份”识别，避免历史调用方误判。
        public const int AppModelErrorNoPackage = 15700;
        public const int AppModelErrorNoPackageLegacy = 157;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
        static extern int GetCurrentPackageFullName(ref int packageFullNameLength, StringBuilder packageFullName);

        static readonly object Sync = new object();
        static RuntimePackageState? cachedState;
        static string cachedFullName;
        static bool? testOverride;
        static Func<RuntimePackageState> testDetectionHook;

        static RuntimePackageState State {
            get {
                lock (Sync) {
                    bool? over = testOverride;
                    if (over.HasValue) return over.Value ? RuntimePackageState.Packaged : RuntimePackageState.Unpackaged;
                    if (!cachedState.HasValue) cachedState = ProbeState();
                    return cachedState.Value;
                }
            }
        }

        // 打包身份的明确肯定。需要保守分支时使用 !IsUnpackaged：Unknown 视作非普通未打包运行。
        public static bool IsPackaged { get { return State == RuntimePackageState.Packaged; } }
        public static bool IsUnpackaged { get { return State == RuntimePackageState.Unpackaged; } }
        public static RuntimePackageState PackageState { get { return State; } }

        // 更新由 Windows / App Installer 管理：打包（或状态未知时保守处理）返回 true，UI 与更新链据此拦截。
        public static bool IsUpdateManagedByWindows { get { return !IsUnpackaged; } }

        public static string ManagedUpdatesNotice(bool english) {
            return english
                ? "Starpost updates are managed by Windows App Installer. Update or repair Starpost in Windows Settings → Apps → Installed apps; the launcher does not download or run MSI installers."
                : "Starpost 由 Windows 应用安装程序（App Installer）管理更新。请在 Windows 设置 → 应用 → 已安装的应用 中选择 Starpost 更新或修复；应用内不再下载或运行 MSI。";
        }

        // 仅测试使用：强制打包/未打包，或注入探测（可用于模拟异常/未知结果）。传 null 关闭覆盖并重新从系统探测。
        internal static void SetOverrideForTests(bool? packaged) {
            lock (Sync) {
                testDetectionHook = null;
                testOverride = packaged;
                cachedState = null;
                cachedFullName = null;
            }
        }

        internal static void SetDetectionHookForTests(Func<RuntimePackageState> hook) {
            lock (Sync) {
                testOverride = null;
                testDetectionHook = hook;
                cachedState = null;
                cachedFullName = null;
            }
        }

        internal static void ResetForTests() {
            lock (Sync) {
                testOverride = null;
                testDetectionHook = null;
                cachedState = null;
                cachedFullName = null;
            }
        }

        static RuntimePackageState ProbeState() {
            try {
                Func<RuntimePackageState> hook = testDetectionHook;
                if (hook != null) return hook();
                string fullName;
                RuntimePackageState state = QueryPackageIdentity(out fullName);
                if (state == RuntimePackageState.Packaged) cachedFullName = fullName;
                return state;
            } catch { return RuntimePackageState.Unknown; }
        }

        // 供测试直接验证 API 结果解释；与真实调用走同一映射。
        internal static RuntimePackageState InterpretPackageResult(int result) {
            switch (result) {
                case ErrorSuccess:
                case ErrorInsufficientBuffer:
                    return RuntimePackageState.Packaged;
                case AppModelErrorNoPackage:
                case AppModelErrorNoPackageLegacy:
                    return RuntimePackageState.Unpackaged;
                default:
                    return RuntimePackageState.Unknown;
            }
        }

        internal static RuntimePackageState QueryPackageIdentity() {
            string fullName;
            return QueryPackageIdentity(out fullName);
        }

        static RuntimePackageState QueryPackageIdentity(out string fullName) {
            fullName = null;
            int length = 0;
            int first;
            try { first = GetCurrentPackageFullName(ref length, null); }
            catch { return RuntimePackageState.Unknown; }
            RuntimePackageState state = InterpretPackageResult(first);
            if (state != RuntimePackageState.Packaged) return state;
            // 第一次调用已证明进程持有包身份。若返回缓冲区不足，再调用一次仅用于读取完整包名作为诊断信息。
            if (first == ErrorInsufficientBuffer && length > 0) {
                try {
                    StringBuilder buffer = new StringBuilder(length);
                    int second = GetCurrentPackageFullName(ref length, buffer);
                    if (InterpretPackageResult(second) == RuntimePackageState.Packaged) fullName = buffer.ToString();
                } catch { }
            }
            return RuntimePackageState.Packaged;
        }

        internal static string PackageFullNameForTests { get { lock (Sync) { return cachedFullName; } } }
    }
}