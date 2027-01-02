using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace Starpost {
    // 与 Windows.ApplicationModel.StartupTaskState 的数值一一对应：Disabled=0, DisabledByUser=1, Enabled=2, DisabledByPolicy=3, EnabledByPolicy=4；Unavailable 为本应用补充。
    public enum StartupStatus {
        Disabled = 0,
        DisabledByUser = 1,
        Enabled = 2,
        DisabledByPolicy = 3,
        EnabledByPolicy = 4,
        Unavailable = 5
    }

    // 自启动后端抽象：非打包版继续 HKCU Run；MSIX 版只通过 Windows.ApplicationModel.StartupTask。测试可注入 fake。
    internal interface IStartupBackend {
        StartupStatus Query();
        StartupStatus RequestEnable();
        void Disable();
    }

    static class StartupManager {
        public const string TaskId = "StarpostStartup";
        const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        const string Name = "Starpost";
        static IStartupBackend backendForTests;

        public static string Command() {
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            return "\"" + exe + "\" --autostart";
        }

        internal static void SetBackendForTests(IStartupBackend backend) { backendForTests = backend; }
        internal static void ClearBackendForTests() { backendForTests = null; }

        static bool IsEnabledStatus(StartupStatus status) {
            return status == StartupStatus.Enabled || status == StartupStatus.EnabledByPolicy;
        }

        static bool RegistryIsEnabled() {
            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false)) {
                    return key != null && String.Equals(key.GetValue(Name) as string, Command(), StringComparison.OrdinalIgnoreCase);
                }
            } catch { return false; }
        }

        static void RegistrySetEnabled(bool on) {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true)) {
                if (key == null) throw new InvalidOperationException("未找到当前账户的启动项。");
                if (on) key.SetValue(Name, Command(), RegistryValueKind.String);
                else key.DeleteValue(Name, false);
            }
        }

        static StartupStatus SafeQuery(IStartupBackend backend) {
            try {
                StartupStatus status = backend.Query();
                if (status >= StartupStatus.Disabled && status <= StartupStatus.Unavailable) return status;
                return StartupStatus.Unavailable;
            } catch { return StartupStatus.Unavailable; }
        }

        static bool UseRegistry() {
            return backendForTests == null && RuntimeMode.IsUnpackaged;
        }

        // 查询当前是否确实启用。打包模式下 DisabledByUser / DisabledByPolicy / Disabled / Unavailable 全部按关闭显示，绝不写 HKCU。
        public static bool IsEnabled() {
            if (backendForTests != null) return IsEnabledStatus(SafeQuery(backendForTests));
            if (UseRegistry()) return RegistryIsEnabled();
            return IsEnabledStatus(SafeQuery(new PackagedStartupBackend()));
        }

        public static StartupStatus Status() {
            if (backendForTests != null) return SafeQuery(backendForTests);
            if (UseRegistry()) return RegistryIsEnabled() ? StartupStatus.Enabled : StartupStatus.Disabled;
            return SafeQuery(new PackagedStartupBackend());
        }

        // 非打包：原 HKCU Run 写入逻辑不变。打包：只能调用 StartupTask.RequestEnableAsync / Disable；失败时抛出带原因的 InvalidOperationException。
        public static void SetEnabled(bool on) {
            if (backendForTests != null) { SetPackagedEnabled(backendForTests, on); return; }
            if (UseRegistry()) { RegistrySetEnabled(on); return; }
            SetPackagedEnabled(new PackagedStartupBackend(), on);
        }

        static void SetPackagedEnabled(IStartupBackend backend, bool on) {
            if (on) {
                StartupStatus result;
                try { result = backend.RequestEnable(); }
                catch (InvalidOperationException) { throw; }
                catch (Exception ex) { throw new InvalidOperationException("未能开启 Windows 启动任务（" + TaskId + "）：" + MessageOf(ex) + "。请在 Windows 设置 → 应用 → 启动 中手动开启。", ex); }
                if (IsEnabledStatus(result)) return;
                if (result == StartupStatus.DisabledByUser) throw new InvalidOperationException("Windows 启动任务（" + TaskId + "）已被用户在 Windows 设置中禁用，应用不能代你开启。请在 Windows 设置 → 应用 → 启动 中允许 Starpost 后再试。");
                if (result == StartupStatus.DisabledByPolicy) throw new InvalidOperationException("Windows 启动任务（" + TaskId + "）被系统策略禁用，应用无法更改。");
                if (result == StartupStatus.Unavailable) throw new InvalidOperationException("Windows 启动任务（" + TaskId + "）当前不可用，未开启启动。");
                throw new InvalidOperationException("Windows 启动任务（" + TaskId + "）没有开启（当前状态：" + result + "）。");
            }
            try { backend.Disable(); }
            catch (InvalidOperationException) { throw; }
            catch (Exception ex) { throw new InvalidOperationException("未能关闭 Windows 启动任务（" + TaskId + "）：" + MessageOf(ex) + "。请在 Windows 设置 → 应用 → 启动 中手动关闭。", ex); }
        }

        static string MessageOf(Exception ex) {
            string message = ex == null ? null : ex.Message;
            if (String.IsNullOrWhiteSpace(message)) return "未知错误";
            message = message.Trim();
            return message.Length > 200 ? message.Substring(0, 200) : message;
        }

        // 设置页状态说明：打包版把 DisabledByUser 等系统状态如实显示为关闭；普通版保持原有口径。
        public static string DetailText(bool english) {
            if (!RuntimeMode.IsUnpackaged) return PackagedStatusText(english);
            bool on = RegistryIsEnabled();
            return english
                ? "Currently: " + (on ? "on" : "off") + ". Opens the main window after Windows sign-in; off by default."
                : "当前：" + (on ? "已开启" : "已关闭") + "。登录 Windows 后打开主窗口，默认关闭。";
        }

        public static string PackagedStatusText(bool english) {
            string prefix = english ? "Managed by Windows startup task (" + TaskId + "). " : "由 Windows 启动任务（" + TaskId + "）管理。";
            return prefix + DescribeStatus(Status(), english);
        }

        internal static string DescribeStatus(StartupStatus status, bool english) {
            switch (status) {
                case StartupStatus.Enabled:
                    return english ? "The startup task is enabled: the main window opens after you sign in to Windows." : "已开启：登录 Windows 后会打开主窗口。";
                case StartupStatus.Disabled:
                    return english ? "The startup task is off: nothing opens automatically after you sign in to Windows." : "已关闭：登录 Windows 后不会自动打开主窗口。";
                case StartupStatus.DisabledByUser:
                    return english ? "Disabled by you in Windows settings; shown as off. Allow Starpost under Settings → Apps → Startup, then turn it on here." : "已被你在 Windows 设置中禁用，当前显示为关闭。请在 Windows 设置 → 应用 → 启动 中允许 Starpost 后，再回到这里开启。";
                case StartupStatus.DisabledByPolicy:
                    return english ? "Disabled by system policy; shown as off." : "已被系统策略禁用，当前显示为关闭。";
                case StartupStatus.EnabledByPolicy:
                    return english ? "Enabled by system policy." : "已由系统策略开启。";
                default:
                    return english ? "The Windows startup task state is currently unavailable." : "暂时无法读取 Windows 启动任务的状态。";
            }
        }

        sealed class RegistryStartupBackend : IStartupBackend {
            public StartupStatus Query() { return RegistryIsEnabled() ? StartupStatus.Enabled : StartupStatus.Disabled; }
            public StartupStatus RequestEnable() { RegistrySetEnabled(true); return Query(); }
            public void Disable() { RegistrySetEnabled(false); }
        }

        // 通过反射调用 WinRT Windows.ApplicationModel.StartupTask，不引用额外 winmd，不改变 Build.py 的 csc 引用集合。
        sealed class PackagedStartupBackend : IStartupBackend {
            const string TypeName = "Windows.ApplicationModel.StartupTask, Windows.ApplicationModel, ContentType=WindowsRuntime";
            const int AsyncStatusCompleted = 1;
            const int AsyncStatusCanceled = 2;
            const int AsyncStatusError = 3;
            const int WaitTimeoutMs = 15000;

            public StartupStatus Query() {
                try {
                    object task = ResolveTask("读取状态");
                    return MapState(ReadState(task));
                } catch (Exception) { return StartupStatus.Unavailable; }
            }

            public StartupStatus RequestEnable() {
                object task = ResolveTask("开启");
                Type returnType;
                object operation = Invoke(task, "RequestEnableAsync", "开启", out returnType);
                object result = AwaitOperation(operation, returnType, "开启");
                int state;
                try { state = Convert.ToInt32(result); }
                catch (Exception) { throw new InvalidOperationException("Windows 启动任务（" + StartupManager.TaskId + "）返回了无法识别的状态。"); }
                return MapState(state);
            }

            public void Disable() {
                object task = ResolveTask("关闭");
                Type ignored;
                Invoke(task, "Disable", "关闭", out ignored);
            }

            static Type ResolveTaskType() {
                Type type = Type.GetType(TypeName, false);
                if (type == null) throw new InvalidOperationException("Windows 启动任务接口不可用：当前系统没有提供 Windows.ApplicationModel.StartupTask。");
                return type;
            }

            object ResolveTask(string action) {
                Type type = ResolveTaskType();
                MethodInfo getAsync = type.GetMethod("GetAsync", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(string) }, null);
                if (getAsync == null) throw new InvalidOperationException("Windows 启动任务接口不可用：缺少 StartupTask.GetAsync。");
                object operation;
                try { operation = getAsync.Invoke(null, new object[] { StartupManager.TaskId }); }
                catch (Exception ex) { throw new InvalidOperationException("Windows 启动任务（" + StartupManager.TaskId + "）不可用，无法" + action + "：" + RootMessage(ex), ex); }
                object task = AwaitOperation(operation, getAsync.ReturnType, action);
                if (task == null) throw new InvalidOperationException("Windows 启动任务（" + StartupManager.TaskId + "）不可用：清单里没有对应的 StartupTask。");
                return task;
            }

            static object Invoke(object instance, string methodName, string action, out Type returnType) {
                returnType = null;
                try {
                    MethodInfo method = instance.GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                    if (method == null) throw new InvalidOperationException("Windows 启动任务接口缺少 " + methodName + "，无法" + action + "。");
                    returnType = method.ReturnType;
                    return method.Invoke(instance, null);
                } catch (InvalidOperationException) { throw; }
                catch (Exception ex) { throw new InvalidOperationException("Windows 启动任务调用失败，无法" + action + "：" + RootMessage(ex), ex); }
            }

            static int ReadState(object task) {
                PropertyInfo property = task.GetType().GetProperty("State", BindingFlags.Public | BindingFlags.Instance);
                if (property == null) throw new InvalidOperationException("Windows 启动任务接口没有提供 State 属性。");
                object value;
                try { value = property.GetValue(task, null); }
                catch (Exception ex) { throw new InvalidOperationException("Windows 启动任务状态读取失败：" + RootMessage(ex), ex); }
                return Convert.ToInt32(value);
            }

            static StartupStatus MapState(int state) {
                switch (state) {
                    case 0: return StartupStatus.Disabled;
                    case 1: return StartupStatus.DisabledByUser;
                    case 2: return StartupStatus.Enabled;
                    case 3: return StartupStatus.DisabledByPolicy;
                    case 4: return StartupStatus.EnabledByPolicy;
                    default: throw new InvalidOperationException("Windows 启动任务返回了无法识别的状态（" + state + "）。");
                }
            }

            // 等待 WinRT IAsyncOperation<T>：运行时对象是 System.__ComObject，GetType().GetInterfaces() 看不到 WinRT 接口；
            // 必须用方法声明返回类型（IAsyncOperation<T> / IAsyncInfo）反射调用 Status 与 GetResults。
            static object AwaitOperation(object operation, Type operationType, string action) {
                if (operation == null) throw new InvalidOperationException("Windows 启动任务接口没有返回异步操作，无法" + action + "。");
                if (operationType == null) throw new InvalidOperationException("Windows 启动任务接口形状不受支持，无法" + action + "。");
                Type asyncInfo = operationType.FullName == "Windows.Foundation.IAsyncInfo" ? operationType : null;
                foreach (Type iface in operationType.GetInterfaces()) {
                    if (iface.FullName == "Windows.Foundation.IAsyncInfo") asyncInfo = iface;
                }
                MethodInfo getResults = operationType.GetMethod("GetResults", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                PropertyInfo statusProperty = asyncInfo == null ? null : asyncInfo.GetProperty("Status");
                if (statusProperty == null || getResults == null) throw new InvalidOperationException("Windows 启动任务接口形状不受支持，无法" + action + "。");
                Stopwatch watch = Stopwatch.StartNew();
                while (true) {
                    int status;
                    try { status = Convert.ToInt32(statusProperty.GetValue(operation, null)); }
                    catch (Exception ex) { throw new InvalidOperationException("Windows 启动任务异步状态读取失败：" + RootMessage(ex), ex); }
                    if (status == AsyncStatusCompleted) break;
                    if (status == AsyncStatusCanceled) throw new InvalidOperationException("Windows 启动任务操作已取消，无法" + action + "。");
                    if (status == AsyncStatusError) {
                        string detail = "未知错误";
                        try { getResults.Invoke(operation, null); }
                        catch (Exception ex) { detail = RootMessage(ex); }
                        throw new InvalidOperationException("Windows 启动任务调用失败，无法" + action + "：" + detail);
                    }
                    if (status != 0) throw new InvalidOperationException("Windows 启动任务返回了未知的异步状态（" + status + "）。");
                    if (watch.ElapsedMilliseconds > WaitTimeoutMs) {
                        try { MethodInfo cancel = asyncInfo.GetMethod("Cancel"); if (cancel != null) cancel.Invoke(operation, null); } catch { }
                        throw new InvalidOperationException("Windows 启动任务操作超时，无法" + action + "。");
                    }
                    Thread.Sleep(15);
                }
                try { return getResults.Invoke(operation, null); }
                catch (Exception ex) { throw new InvalidOperationException("Windows 启动任务调用失败，无法" + action + "：" + RootMessage(ex), ex); }
            }

            static string RootMessage(Exception ex) {
                while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
                string message = ex == null ? null : ex.Message;
                if (String.IsNullOrWhiteSpace(message) && ex != null && ex.InnerException != null) message = ex.InnerException.Message;
                if (String.IsNullOrWhiteSpace(message)) return "未知错误";
                message = message.Trim();
                return message.Length > 240 ? message.Substring(0, 240) : message;
            }
        }
    }
}
