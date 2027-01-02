using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;

namespace Starpost {
// 签名应用更新的最小信任边界：清单必须先通过 RSA 公钥验签，之后才解析字段。
public static class AppUpdates {
    // ===== 生产更新源（签名清单与固定 RSA 公钥） =====
    // 清单由更新发布私钥签名；下载包须通过摘要、Authenticode 与证书指纹核对。
    // 配置缺失时，手动检查会说明原因，启动检查保留当前版本并跳过。
    public const string ProductionManifestUrl = "https://raw.githubusercontent.com/VestFur/Starpost/main/updates/stable.json";
    public const string ProductionPublicKeyXml = @"<RSAKeyValue><Modulus>mspUvCjshltufBqy5z+QzBrxGB/IUc3Xihp0LqhTHMSrSbMRCo5fuWfJsXG83tO5zXHWI2587+XUa/Ls1kF48zCc8SUC9MX4ORGjMK2lr6JZy0ZZc9q3JVXVxxnDNTFZVlkXlucBcvDCWTSJpGxmaIovry6EFNnManuHSqW/yfWV8DEGK09TRzl5rBnbyfCVDSc6Sp8CO6lppS14TtXnJIYe5hLwvoQ2hGnRlmj05f/m6gz/3na0f5dzZqlVwtsSTnhyrMaiVpO2nYuedlvZnufzIX29OqAfBXQaU/SRvKyYQk0yWpqkDPlpCgpzxSJjMWxqaueINl0hSK0aMJDT81utIdUzYPOvt/WHu0/ZNr7dE+2AorkxnyCpXs/s7NgXOdN0hKP3L8i5Nvb7bjL2hq/sBqo7mq/L8Q5fQOHPYrRfNUO/MsAkFMfve/iomQtwncEqUusgCeKDDWjumks/rhZOmfmHw1fbIixuX57A0gXHTJCIigY5Lu5/KExmsEf1</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
    public const string ProductionChannel = "stable";
    public const string ProductionAllowedHosts = "raw.githubusercontent.com,github.com,*.githubusercontent.com";

    // 测试夹具可调整这些内部设置；生产界面与配置文件均不能写入。
    internal static string SettingManifestUrl = ProductionManifestUrl;
    internal static string SettingPublicKeyXml = ProductionPublicKeyXml;
    internal static string SettingChannel = ProductionChannel;
    internal static string SettingAllowedHosts = ProductionAllowedHosts;
    internal static bool SettingAllowLoopbackHttpForTests = false;
    internal static int SettingConnectTimeoutMs = 10000;
    internal static int SettingReadWriteTimeoutMs = 30000;
    internal static int SettingManifestTimeoutMs = 15000;
    internal static int SettingDownloadTimeoutMs = 180000;
    internal static int SettingMaxRedirects = 3;
    internal static int SettingMaxManifestBytes = 256 * 1024;
    internal static int SettingMaxPayloadBytes = 64 * 1024;
    internal static long SettingMaxPackageBytes = 512L * 1024 * 1024;
    internal const long MinimumDownloadBytesPerSecond = 64L * 1024;
    internal static long DownloadTimeoutMs(long size) {
        long transfer = size <= 0 ? 0 : (size / MinimumDownloadBytesPerSecond + 1) * 1000L;
        return Math.Max((long)SettingDownloadTimeoutMs, transfer + SettingReadWriteTimeoutMs);
    }
    internal static int SettingMaxNotesLength = 4000;
    internal static Func<string, string> InstallerSignerReader = AuthenticodeSignerSha256;

    const string ManifestFormat = "starpost-update-v1";
    const long ProgressStep = 262144;
    static int downloading;
    static readonly Regex VersionPattern = new Regex(@"\A[0-9]{1,3}(\.[0-9]{1,3}){1,3}\z", RegexOptions.CultureInvariant);
    static readonly Regex ChannelPattern = new Regex(@"\A[a-z0-9][a-z0-9._-]{0,31}\z", RegexOptions.CultureInvariant);
    static readonly Regex Sha256Pattern = new Regex(@"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant);
    static readonly Regex AllowedHostPattern = new Regex(@"\A(?:\*\.)?[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public static string Channel { get { return SettingChannel ?? ""; } }
    public static bool IsDownloading { get { return Thread.VolatileRead(ref downloading) != 0; } }
    public static bool IsConfigured { get { return ConfigurationProblem() == null; } }

    // 打包（MSIX）模式下应用由 Windows / App Installer 管理更新，应用内不下载也不运行 MSI/EXE 安装包。
    internal const string PackagedUpdateMessage = "Starpost 由 Windows 应用安装程序（App Installer）管理更新。请在 Windows 设置 → 应用 → 已安装的应用 中更新 Starpost，应用内不再下载或运行安装包。";

    // RuntimeMode 是进程内唯一判定入口。早期独立更新测试只编译 AppUpdates.cs + CheckAppUpdates.cs；
    // 找不到 RuntimeMode 类型时按未打包兼容（生产构建始终包含 RuntimeMode.cs）。
    static bool IsPackagedRuntime() {
        try {
            Type type = typeof(AppUpdates).Assembly.GetType("Starpost.RuntimeMode", false);
            if (type == null) return false;
            PropertyInfo property = type.GetProperty("IsUnpackaged", BindingFlags.Public | BindingFlags.Static);
            if (property == null) return false;
            object value = property.GetValue(null, null);
            return value is bool && !(bool)value; // 打包或状态未知都按托管更新处理，保守拦截
        } catch { return false; }
    }

    public static bool IsSelfUpdateSupported { get { return !IsPackagedRuntime(); } }

    static void RequireUnpackaged() {
        if (IsPackagedRuntime()) throw new UpdateException(PackagedUpdateMessage);
    }

    public static string ConfigurationProblem() {
        if (String.IsNullOrWhiteSpace(SettingManifestUrl) || String.IsNullOrWhiteSpace(SettingPublicKeyXml) ||
            String.IsNullOrWhiteSpace(SettingChannel) || String.IsNullOrWhiteSpace(SettingAllowedHosts))
            return "更新服务尚未配置：请在 Engine/AppUpdates.cs 中填写签名清单 HTTPS 地址、RSA 公钥、通道与允许的来源主机，再重新构建。";
        if (!ChannelPattern.IsMatch(SettingChannel))
            return "更新通道配置无效：只能使用小写字母、数字、点、下划线和连字符。";
        try {
            ValidateAllowedHosts(SettingAllowedHosts);
            ValidatePublicKeyXml(SettingPublicKeyXml);
            ParseSourceUri(SettingManifestUrl, false);
        } catch (UpdateException ex) { return ex.Message; }
        return null;
    }

    static void RequireConfigured() {
        string problem = ConfigurationProblem();
        if (problem != null) throw new UpdateException(problem);
    }

    // ===== 清单读取与签名验证 =====
    public static UpdateInfo CheckForUpdate(string currentVersion, CancellationToken ct) {
        RequireUnpackaged();
        RequireConfigured();
        ValidateVersion(currentVersion, "当前版本");
        Uri manifestUri = ParseSourceUri(SettingManifestUrl, false);
        using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct)) {
            timeout.CancelAfter(SettingManifestTimeoutMs);
            try {
                byte[] bytes = FetchBytes(manifestUri, SettingMaxManifestBytes, timeout.Token);
                string json;
                try { json = new UTF8Encoding(false, true).GetString(bytes); }
                catch { throw new UpdateException("更新清单不是有效的 UTF-8 文本。"); }
                UpdateInfo info = ParseManifest(json);
                if (CompareVersions(info.Version, currentVersion) <= 0) return null;
                return info;
            } catch (OperationCanceledException) {
                if (ct.IsCancellationRequested) throw;
                throw new UpdateException("检查更新超时，请稍后重试。");
            } catch (UpdateException) {
                throw;
            } catch (IOException) {
                throw new UpdateException("读取更新清单失败，连接可能已中断。");
            } catch (WebException) {
                throw new UpdateException("读取更新清单时网络请求失败。");
            } catch (Exception) {
                throw new UpdateException("检查更新失败，请稍后重试。");
            }
        }
    }

    internal static UpdateInfo ParseManifest(string json) {
        RequireConfigured();
        if (json == null || Encoding.UTF8.GetByteCount(json) > SettingMaxManifestBytes) throw new UpdateException("更新清单为空或超出大小限制。");
        Dictionary<string, object> root = DeserializeMap(json);
        if (root == null) throw new UpdateException("更新清单格式无效。");
        string format = RequiredString(root, "format");
        if (!String.Equals(format, ManifestFormat, StringComparison.Ordinal)) throw new UpdateException("更新清单格式版本不受支持。");
        string payloadText = RequiredString(root, "payload");
        string signatureText = RequiredString(root, "signature");
        if (payloadText.Length > ((SettingMaxPayloadBytes * 4 + 2) / 3 + 16)) throw new UpdateException("更新清单负载超出大小限制。");
        if (signatureText.Length == 0 || signatureText.Length > 2048) throw new UpdateException("更新清单签名长度无效。");
        byte[] payloadBytes, signatureBytes;
        try {
            payloadBytes = Convert.FromBase64String(payloadText);
            signatureBytes = Convert.FromBase64String(signatureText);
        } catch (FormatException) { throw new UpdateException("更新清单编码无效。"); }
        if (payloadBytes.Length == 0 || payloadBytes.Length > SettingMaxPayloadBytes) throw new UpdateException("更新清单负载超出大小限制。");
        VerifySignature(payloadBytes, signatureBytes);
        string payloadJson;
        try { payloadJson = new UTF8Encoding(false, true).GetString(payloadBytes); }
        catch { throw new UpdateException("更新清单负载不是有效的 UTF-8 文本。"); }
        Dictionary<string, object> payload = DeserializeMap(payloadJson);
        if (payload == null) throw new UpdateException("更新清单负载格式无效。");

        string version = RequiredString(payload, "version");
        ValidateVersion(version, "更新版本");
        string channel = RequiredString(payload, "channel");
        if (!ChannelPattern.IsMatch(channel) || !String.Equals(channel, SettingChannel, StringComparison.OrdinalIgnoreCase))
            throw new UpdateException("更新清单不属于当前发布通道（" + SettingChannel + "）。");
        Uri url = ParseSourceUri(RequiredString(payload, "url"), true);
        string sha256 = NormalizeSha256(RequiredString(payload, "sha256"), "sha256");
        string signer = NormalizeSha256(RequiredString(payload, "signerSha256"), "signerSha256");
        long size = RequiredSize(payload);
        if (size <= 0 || size > SettingMaxPackageBytes) throw new UpdateException("更新包大小超出限制。");
        string notes = RequiredString(payload, "notes");
        if (notes.Length > SettingMaxNotesLength) throw new UpdateException("更新说明过长。");
        string published = RequiredString(payload, "publishedAt");
        DateTimeOffset publishedAt;
        if (!DateTimeOffset.TryParse(published, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out publishedAt))
            throw new UpdateException("更新清单的发布时间格式无效。");
        return new UpdateInfo(version, channel, url.AbsoluteUri, sha256, signer, size, notes, publishedAt);
    }

    static Dictionary<string, object> DeserializeMap(string json) {
        try {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = Math.Max(1024, SettingMaxManifestBytes);
            serializer.RecursionLimit = 32;
            return serializer.DeserializeObject(json) as Dictionary<string, object>;
        } catch (Exception) { throw new UpdateException("更新清单 JSON 格式无效。"); }
    }

    static string RequiredString(Dictionary<string, object> map, string key) {
        object value;
        if (!map.TryGetValue(key, out value) || value == null) throw new UpdateException("更新清单缺少字段：" + key + "。");
        string text = value as string;
        if (text == null) throw new UpdateException("更新清单字段类型无效：" + key + "。");
        return text;
    }

    static long RequiredSize(Dictionary<string, object> map) {
        object value;
        if (!map.TryGetValue("size", out value) || value == null || value is string || value is bool) throw new UpdateException("更新清单的 size 字段无效。");
        try {
            decimal d = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            if (d != Decimal.Truncate(d) || d <= 0 || d > Int64.MaxValue) throw new UpdateException("更新清单的 size 字段无效。");
            return (long)d;
        } catch (UpdateException) { throw; } catch (Exception) { throw new UpdateException("更新清单的 size 字段无效。"); }
    }

    static void ValidateVersion(string value, string label) {
        if (value == null || !VersionPattern.IsMatch(value)) throw new UpdateException(label + "格式无效。");
    }

    static int[] VersionParts(string value, string label) {
        ValidateVersion(value, label);
        string[] parts = value.Split('.');
        int[] result = new int[4];
        for (int i = 0; i < parts.Length; i++) result[i] = Int32.Parse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture);
        return result;
    }

    internal static int CompareVersions(string left, string right) {
        int[] a = VersionParts(left, "版本");
        int[] b = VersionParts(right, "版本");
        for (int i = 0; i < 4; i++) if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
        return 0;
    }

    static string NormalizeSha256(string value, string label) {
        if (value == null || !Sha256Pattern.IsMatch(value)) throw new UpdateException("更新清单的 " + label + " 摘要格式无效。");
        return value.ToLowerInvariant();
    }

    // ===== 来源白名单与地址约束 =====
    static Uri ParseSourceUri(string raw, bool package) {
        if (String.IsNullOrWhiteSpace(raw) || raw.Length > 2048) throw new UpdateException("更新地址无效。");
        Uri uri;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out uri)) throw new UpdateException("更新地址无效。");
        return ValidateSourceUri(uri, package);
    }

    internal static Uri ValidateSourceUri(Uri uri, bool package) {
        if (uri == null || !uri.IsAbsoluteUri) throw new UpdateException("更新地址无效。");
        if (!String.IsNullOrEmpty(uri.UserInfo) || !String.IsNullOrEmpty(uri.Fragment)) throw new UpdateException("更新地址不能包含账户信息或片段。");
        string host = uri.DnsSafeHost;
        if (String.IsNullOrEmpty(host)) throw new UpdateException("更新地址无效。");
        bool https = String.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase);
        bool testLoop = SettingAllowLoopbackHttpForTests && String.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) && IsLoopbackHost(host);
        if (!https && !testLoop) throw new UpdateException("更新地址必须使用 HTTPS。");
        if (https && !uri.IsDefaultPort) throw new UpdateException("更新地址必须使用默认 HTTPS 端口。");
        if (!HostAllowed(host)) throw new UpdateException("更新来源不在允许的主机列表内：" + host + "。");
        if (package) {
            string ext = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
            if (ext != ".exe" && ext != ".msi") throw new UpdateException("更新安装包地址必须指向 .exe 或 .msi 文件。");
        }
        return uri;
    }

    static bool IsLoopbackHost(string host) {
        return String.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
               String.Equals(host, "::1", StringComparison.OrdinalIgnoreCase) ||
               String.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase);
    }

    static void ValidateAllowedHosts(string hosts) {
        if (String.IsNullOrWhiteSpace(hosts)) throw new UpdateException("更新来源主机列表为空。");
        string[] entries = hosts.Split(new char[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < entries.Length; i++) {
            string entry = entries[i].Trim();
            if (entry.Length == 0 || !AllowedHostPattern.IsMatch(entry))
                throw new UpdateException("更新来源主机列表包含无效条目：" + entry + "。");
        }
    }

    static bool HostAllowed(string host) {
        if (String.IsNullOrWhiteSpace(SettingAllowedHosts)) return false;
        string target = host.TrimEnd('.').ToLowerInvariant();
        string[] entries = SettingAllowedHosts.Split(new char[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < entries.Length; i++) {
            string entry = entries[i].Trim().TrimEnd('.').ToLowerInvariant();
            if (entry.Length == 0) continue;
            if (entry.StartsWith("*.", StringComparison.Ordinal)) {
                string suffix = entry.Substring(1);
                if (target.Length > suffix.Length && target.EndsWith(suffix, StringComparison.Ordinal)) return true;
            } else if (String.Equals(target, entry, StringComparison.Ordinal)) {
                return true;
            }
        }
        return false;
    }

    // ===== 受控 HTTPS 读取：禁用自动跳转与 cookies，逐跳核对白名单 =====
    static byte[] FetchBytes(Uri uri, int maxBytes, CancellationToken ct) {
        using (HttpWebResponse res = OpenGet(uri, SettingMaxRedirects, ct)) {
            if (res.ContentLength > maxBytes) throw new UpdateException("更新清单超出大小限制。");
            using (ct.Register(delegate { try { res.Close(); } catch { } }))
            using (Stream stream = res.GetResponseStream()) {
                MemoryStream data = new MemoryStream();
                byte[] buffer = new byte[8192];
                int n;
                while ((n = ReadChunk(stream, buffer, ct)) > 0) {
                    if (data.Length + n > maxBytes) throw new UpdateException("更新清单超出大小限制。");
                    data.Write(buffer, 0, n);
                }
                return data.ToArray();
            }
        }
    }

    static int ReadChunk(Stream stream, byte[] buffer, CancellationToken ct) {
        try {
            ct.ThrowIfCancellationRequested();
            return stream.Read(buffer, 0, buffer.Length);
        } catch (OperationCanceledException) { throw; }
        catch (Exception) {
            if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
            throw;
        }
    }

    static HttpWebResponse OpenGet(Uri uri, int redirectsLeft, CancellationToken ct) {
        ct.ThrowIfCancellationRequested();
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(uri);
        req.Method = "GET";
        req.UserAgent = "Starpost-Updater/3.4";
        req.Accept = "application/json, application/octet-stream";
        req.AllowAutoRedirect = false;
        req.AutomaticDecompression = DecompressionMethods.None;
        req.CookieContainer = null;
        req.UseDefaultCredentials = false;
        req.Credentials = null;
        req.PreAuthenticate = false;
        req.Timeout = SettingConnectTimeoutMs;
        req.ReadWriteTimeout = SettingReadWriteTimeoutMs;
        req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        req.KeepAlive = false;
        if (SettingAllowLoopbackHttpForTests && IsLoopbackHost(uri.DnsSafeHost)) req.Proxy = new WebProxy();

        HttpWebResponse res = null;
        using (ct.Register(delegate { try { req.Abort(); } catch { } })) {
            try {
                res = (HttpWebResponse)req.GetResponse();
            } catch (WebException ex) {
                if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                HttpWebResponse bad = ex.Response as HttpWebResponse;
                if (bad != null) { int code = (int)bad.StatusCode; bad.Close(); throw new UpdateException("更新服务器返回 HTTP " + code + "。"); }
                if (ex.Status == WebExceptionStatus.Timeout || ex.Status == WebExceptionStatus.RequestCanceled) throw new UpdateException("连接更新服务器超时，请稍后重试。");
                if (ex.Status == WebExceptionStatus.SecureChannelFailure || ex.Status == WebExceptionStatus.TrustFailure) throw new UpdateException("更新服务器 HTTPS 证书校验失败。");
                throw new UpdateException("无法连接更新服务器（" + ex.Status + "）。");
            }
        }
        bool keep = false;
        try {
            int status = (int)res.StatusCode;
            bool redirect = status == 301 || status == 302 || status == 303 || status == 307 || status == 308;
            if (status == 200) { keep = true; return res; }
            string location = redirect ? res.Headers["Location"] : null;
            res.Close(); res = null;
            if (!redirect) throw new UpdateException("更新服务器返回了意外的 HTTP 状态（" + status + "）。");
            if (String.IsNullOrEmpty(location)) throw new UpdateException("更新服务器重定向缺少目标地址。");
            if (redirectsLeft <= 0) throw new UpdateException("更新地址跳转次数超过限制。");
            Uri next;
            if (!Uri.TryCreate(uri, location, out next)) throw new UpdateException("更新重定向地址无效。");
            // Redirect targets such as GitHub release-assets CDN URLs may omit the
            // installer suffix. The signed manifest's initial package URL still
            // carries it, and every redirect hop must pass the same origin rules.
            ValidateSourceUri(next, false);
            return OpenGet(next, redirectsLeft - 1, ct);
        } finally {
            if (!keep && res != null) { try { res.Close(); } catch { } }
        }
    }

    // ===== RSA 公钥验签（PKCS#1 v1.5 + SHA-256） =====
    static void VerifySignature(byte[] payload, byte[] signature) {
        ValidatePublicKeyXml(SettingPublicKeyXml);
        using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider()) {
            rsa.PersistKeyInCsp = false;
            try { rsa.FromXmlString(SettingPublicKeyXml); }
            catch { throw new UpdateException("更新公钥配置无效：需要 RSA 公钥 XML（RSAKeyValue）。"); }
            RSAParameters key = rsa.ExportParameters(false);
            if (key.Modulus == null || key.Modulus.Length < 256 || key.Exponent == null || key.Exponent.Length == 0 || key.Exponent.Length > 8)
                throw new UpdateException("更新公钥强度不足：至少需要 2048 位 RSA 公钥。");
            if (signature == null || signature.Length != key.Modulus.Length) throw new UpdateException("更新清单签名无效。");
            bool ok;
            try { ok = rsa.VerifyData(payload, CryptoConfig.MapNameToOID("SHA256"), signature); }
            catch { ok = false; }
            if (!ok) throw new UpdateException("更新清单签名校验失败，清单可能被篡改或签名不匹配。");
        }
    }

    static void ValidatePublicKeyXml(string xml) {
        if (String.IsNullOrWhiteSpace(xml) || xml.Length > 8192) throw new UpdateException("更新公钥配置无效：需要 RSA 公钥 XML（RSAKeyValue）。");
        try {
            XmlDocument doc = new XmlDocument();
            doc.XmlResolver = null;
            doc.LoadXml(xml);
            if (doc.DocumentType != null) throw new UpdateException("更新公钥不能包含文档类型声明。");
            XmlElement root = doc.DocumentElement;
            if (root == null || root.Name != "RSAKeyValue") throw new UpdateException("更新公钥配置无效：需要 RSA 公钥 XML（RSAKeyValue）。");
            int modulusCount = 0, exponentCount = 0;
            foreach (XmlNode node in root.ChildNodes) {
                if (node.NodeType != XmlNodeType.Element) continue;
                if (node.Name == "Modulus") { modulusCount++; continue; }
                if (node.Name == "Exponent") { exponentCount++; continue; }
                throw new UpdateException("更新公钥只能包含 Modulus 与 Exponent，请勿填入私钥。");
            }
            if (modulusCount != 1 || exponentCount != 1) throw new UpdateException("更新公钥配置无效：必须且只能包含一个 Modulus 与一个 Exponent。");
            byte[] modulus, exponent;
            try {
                XmlElement modulusNode = (XmlElement)root.SelectSingleNode("Modulus");
                XmlElement exponentNode = (XmlElement)root.SelectSingleNode("Exponent");
                if (HasElementChildren(modulusNode) || HasElementChildren(exponentNode))
                    throw new UpdateException("更新公钥配置无效：Modulus 与 Exponent 必须是 Base64 文本。");
                modulus = Convert.FromBase64String(modulusNode.InnerText.Trim());
                exponent = Convert.FromBase64String(exponentNode.InnerText.Trim());
            } catch (UpdateException) { throw; }
            catch (Exception) { throw new UpdateException("更新公钥配置无效：Modulus 或 Exponent 不是有效的 Base64。"); }
            if (modulus.Length < 256)
                throw new UpdateException("更新公钥强度不足：至少需要 2048 位 RSA 公钥。");
            if (exponent.Length == 0 || exponent.Length > 8 || (exponent[exponent.Length - 1] & 1) == 0 || (exponent.Length == 1 && exponent[0] == 1))
                throw new UpdateException("更新公钥配置无效：Exponent 无效。");
        } catch (UpdateException) { throw; }
        catch (Exception) { throw new UpdateException("更新公钥配置无效：需要 RSA 公钥 XML（RSAKeyValue）。"); }
    }

    static bool HasElementChildren(XmlElement element) {
        foreach (XmlNode child in element.ChildNodes) if (child.NodeType == XmlNodeType.Element) return true;
        return false;
    }

    // ===== 下载、摘要与 Authenticode 校验 =====
    public static string DownloadAndVerify(UpdateInfo update, CancellationToken ct, Action<long, long> progress) {
        RequireUnpackaged();
        if (update == null) throw new UpdateException("没有可下载的更新。");
        if (Interlocked.CompareExchange(ref downloading, 1, 0) != 0) throw new UpdateException("已有更新正在下载，请等待当前下载完成。");
        try {
            Uri uri = ValidateSourceUri(new Uri(update.Url), true);
            if (update.Size <= 0 || update.Size > SettingMaxPackageBytes) throw new UpdateException("更新包大小超出限制。");
            using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct)) {
                // Total budget scales with declared size: a 512 MiB package is allowed to finish at a slow but steady link.
                timeout.CancelAfter(TimeSpan.FromMilliseconds(DownloadTimeoutMs(update.Size)));
                try {
                    return DownloadCore(update, uri, progress, timeout.Token);
                } catch (OperationCanceledException) {
                    if (ct.IsCancellationRequested) throw;
                    throw new UpdateException("下载更新超时，请稍后重试。");
                }
            }
        } catch (UpdateException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (UnauthorizedAccessException) { throw new UpdateException("无法写入更新临时目录，请检查本机临时目录权限。"); }
        catch (IOException) { throw new UpdateException("下载更新失败，连接可能已中断。"); }
        catch (WebException) { throw new UpdateException("下载更新时网络请求失败。"); }
        catch (Exception) { throw new UpdateException("下载更新失败，请稍后重试。"); }
        finally { Interlocked.Exchange(ref downloading, 0); }
    }

    static string DownloadCore(UpdateInfo update, Uri uri, Action<long, long> progress, CancellationToken ct) {
        RequireUnpackaged();
        Directory.CreateDirectory(UpdatesRoot());
        string dir = Path.Combine(UpdatesRoot(), "update-" + update.Version + "-" + Guid.NewGuid().ToString("N"));
        string ext = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
        if (ext != ".exe" && ext != ".msi") throw new UpdateException("更新安装包地址必须指向 .exe 或 .msi 文件。");
        string file = Path.Combine(dir, "StarpostSetup-" + update.Version + ext);
        Directory.CreateDirectory(dir);
        try {
            using (HttpWebResponse res = OpenGet(uri, SettingMaxRedirects, ct)) {
                if (res.ContentLength >= 0 && res.ContentLength != update.Size) throw new UpdateException("更新包大小与签名清单不一致。");
                using (ct.Register(delegate { try { res.Close(); } catch { } }))
                using (Stream stream = res.GetResponseStream())
                using (FileStream output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    byte[] buffer = new byte[65536];
                    long total = 0, lastReport = 0;
                    int n;
                    while ((n = ReadChunk(stream, buffer, ct)) > 0) {
                        total += n;
                        if (total > update.Size) throw new UpdateException("更新包超出签名清单声明的大小。");
                        output.Write(buffer, 0, n);
                        if (progress != null && (total - lastReport >= ProgressStep || total == update.Size)) {
                            progress(total, update.Size);
                            lastReport = total;
                        }
                    }
                    output.Flush();
                    if (total != update.Size) throw new UpdateException("更新包大小与签名清单不一致。");
                }
            }
            VerifyPackage(update, file);
            if (progress != null) progress(update.Size, update.Size);
            return file;
        } catch {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            throw;
        }
    }

    // 已校验安装包可按版本、哈希与签名者复用；任何字段变化或文件被改动时重新校验会拒绝旧包。
    public static string FindVerifiedDownload(UpdateInfo update) {
        if (IsPackagedRuntime()) return null;
        if (update == null) return null;
        try {
            string root = UpdatesRoot();
            if (!Directory.Exists(root)) return null;
            string ext = Path.GetExtension(new Uri(update.Url).AbsolutePath).ToLowerInvariant();
            string name = "StarpostSetup-" + update.Version + ext;
            string[] dirs = Directory.GetDirectories(root, "update-" + update.Version + "-*");
            for (int i = 0; i < dirs.Length; i++) {
                string candidate = Path.Combine(dirs[i], name);
                try { VerifyPackage(update, candidate); return candidate; } catch { }
            }
        } catch { }
        return null;
    }

    static void VerifyPackage(UpdateInfo update, string path) {
        FileInfo fi = new FileInfo(path);
        if (!fi.Exists || fi.Length != update.Size) throw new UpdateException("更新包大小与签名清单不一致。");
        if (!String.Equals(ComputeFileSha256(path), update.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new UpdateException("更新包 SHA-256 校验失败，已丢弃下载文件。");
        string signer = null;
        Func<string, string> reader = InstallerSignerReader;
        try { if (reader != null) signer = reader(path); } catch { signer = null; }
        if (String.IsNullOrEmpty(signer)) throw new UpdateException("安装包未通过 Windows 数字签名验证（未签名、签名损坏或证书不可用）。");
        if (!String.Equals(signer.Trim(), update.SignerSha256, StringComparison.OrdinalIgnoreCase))
            throw new UpdateException("安装包签名证书指纹与签名清单不一致。");
    }

    static string ComputeFileSha256(string path) {
        using (FileStream file = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create()) return Hex(sha.ComputeHash(file));
    }

    static string Hex(byte[] hash) {
        return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
    }

    internal static string UpdatesRoot() {
        return Path.Combine(Path.GetTempPath(), "Starpost", "updates");
    }

    // ===== 打开安装向导：只允许本次更新缓存内、复核通过的安装包，不带静默参数 =====
    internal static ProcessStartInfo PrepareInstallerLaunch(UpdateInfo update, string verifiedPath) {
        RequireUnpackaged();
        if (update == null || String.IsNullOrWhiteSpace(verifiedPath)) throw new UpdateException("没有已校验的更新包。");
        string root = Path.GetFullPath(UpdatesRoot()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full;
        try { full = Path.GetFullPath(verifiedPath); } catch { throw new UpdateException("更新包路径无效。"); }
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new UpdateException("更新包路径不在本次更新缓存目录内。");
        if (!File.Exists(full)) throw new UpdateException("更新包已不存在，请重新检查更新并下载。");
        VerifyPackage(update, full);
        return new ProcessStartInfo { FileName = full, UseShellExecute = true, Verb = "open", Arguments = "" };
    }

    public static void OpenInstaller(UpdateInfo update, string verifiedPath) {
        RequireUnpackaged();
        ProcessStartInfo info = PrepareInstallerLaunch(update, verifiedPath);
        try { Process.Start(info); }
        catch (Exception) { throw new UpdateException("未能打开安装向导，请检查文件关联或稍后重试。"); }
    }

    // ===== Windows Authenticode（WinVerifyTrust）与签名证书指纹 =====
    internal static string AuthenticodeSignerSha256(string path) {
        try {
            if (String.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            int trust = VerifyEmbeddedSignature(path);
            if (!IsAllowedAuthenticodeTrust(trust)) return null;
            X509Certificate cert = X509Certificate.CreateFromSignedFile(path);
            if (cert == null) return null;
            using (SHA256 sha = SHA256.Create()) return Hex(sha.ComputeHash(cert.GetRawCertData()));
        } catch { return null; }
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, IntPtr pWVTData);

    [StructLayout(LayoutKind.Sequential)]
    struct WINTRUST_FILE_INFO {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WINTRUST_DATA {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    // Only a fully trusted signature (0) or an untrusted-root chain (CERT_E_UNTRUSTEDROOT) may proceed.
    // In the latter case WinVerifyTrust still verified the file digest and signer signature; the
    // caller must match the embedded certificate SHA-256 to the RSA-signed manifest before trusting it.
    internal static bool IsAllowedAuthenticodeTrust(int hresult) {
        return hresult == 0 || hresult == unchecked((int)0x800B0109);
    }

    internal static int VerifyEmbeddedSignature(string path) {
        IntPtr pPath = IntPtr.Zero, pFile = IntPtr.Zero, pData = IntPtr.Zero;
        try {
            pPath = Marshal.StringToHGlobalUni(path);
            WINTRUST_FILE_INFO fileInfo = new WINTRUST_FILE_INFO();
            fileInfo.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO));
            fileInfo.pcwszFilePath = pPath;
            pFile = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            Marshal.StructureToPtr(fileInfo, pFile, false);

            WINTRUST_DATA data = new WINTRUST_DATA();
            data.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA));
            data.dwUIChoice = 2;            // WTD_UI_NONE
            data.fdwRevocationChecks = 1;   // WTD_REVOKE_WHOLECHAIN
            data.dwUnionChoice = 1;         // WTD_CHOICE_FILE
            data.pFile = pFile;
            data.dwStateAction = 1;         // WTD_STATEACTION_VERIFY
            data.dwProvFlags = 0x80;         // WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT (online revocation, no cache-only shortcut)
            pData = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_DATA)));
            Marshal.StructureToPtr(data, pData, false);

            Guid action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            int result = WinVerifyTrust(IntPtr.Zero, action, pData);
            data = (WINTRUST_DATA)Marshal.PtrToStructure(pData, typeof(WINTRUST_DATA));
            data.dwStateAction = 2;         // WTD_STATEACTION_CLOSE
            Marshal.StructureToPtr(data, pData, false);
            WinVerifyTrust(IntPtr.Zero, action, pData);
            return result;
        } catch { return -1; }
        finally {
            if (pData != IntPtr.Zero) Marshal.FreeHGlobal(pData);
            if (pFile != IntPtr.Zero) Marshal.FreeHGlobal(pFile);
            if (pPath != IntPtr.Zero) Marshal.FreeHGlobal(pPath);
        }
    }
}

public sealed class UpdateInfo {
    internal UpdateInfo(string version, string channel, string url, string sha256, string signerSha256, long size, string notes, DateTimeOffset publishedAt) {
        Version = version; Channel = channel; Url = url; Sha256 = sha256; SignerSha256 = signerSha256;
        Size = size; Notes = notes ?? ""; PublishedAt = publishedAt;
    }
    public string Version { get; private set; }
    public string Channel { get; private set; }
    public string Url { get; private set; }
    public string Sha256 { get; private set; }
    public string SignerSha256 { get; private set; }
    public long Size { get; private set; }
    public string Notes { get; private set; }
    public DateTimeOffset PublishedAt { get; private set; }
}

public sealed class UpdateException : Exception {
    public UpdateException(string message) : base(message) { }
}
}