using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Starpost {
// Offline fixture for signed application updates: temporary RSA key and loopback HTTP server only.
public static class CheckAppUpdates {
    static int checks;
    static readonly List<string> createdFiles = new List<string>();

    static void That(bool ok, string label) {
        if (!ok) throw new Exception("FAIL: " + label);
        checks++;
        Console.WriteLine("PASS: " + label);
    }

    static Exception Capture(Action action) {
        try { action(); return null; } catch (Exception ex) { return ex; }
    }

    static void Rejects(string label, Action action) {
        Exception ex = Capture(action);
        if (!(ex is UpdateException)) That(false, label + " expected UpdateException, got " + (ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message));
        That(true, label);
    }

    static void RejectsWith(string label, Action action, string fragment) {
        Exception ex = Capture(action);
        bool ok = ex is UpdateException && ex.Message.IndexOf(fragment, StringComparison.Ordinal) >= 0;
        if (!ok) That(false, label + " expected '" + fragment + "' but got " + (ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message));
        That(true, label + " (" + ex.Message + ")");
    }

    static string Sha256Hex(byte[] data) {
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    static Dictionary<string, object> Map(string json) {
        return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
    }

    static string BuildPayload(string version, string channel, string url, string sha256, string signerSha256, object size, string notes, string publishedAt) {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["version"] = version;
        m["channel"] = channel;
        m["url"] = url;
        m["sha256"] = sha256;
        m["signerSha256"] = signerSha256;
        m["size"] = size;
        m["notes"] = notes;
        m["publishedAt"] = publishedAt;
        return new JavaScriptSerializer().Serialize(m);
    }

    static string Mutate(string payloadJson, string key, object value) {
        Dictionary<string, object> map = Map(payloadJson);
        map[key] = value;
        return new JavaScriptSerializer().Serialize(map);
    }

    static string RemoveField(string payloadJson, string key) {
        Dictionary<string, object> map = Map(payloadJson);
        map.Remove(key);
        return new JavaScriptSerializer().Serialize(map);
    }

    static string MakeManifest(RSACryptoServiceProvider rsa, string payloadJson) {
        byte[] payload = Encoding.UTF8.GetBytes(payloadJson);
        byte[] signature = rsa.SignData(payload, "SHA256");
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["format"] = "starpost-update-v1";
        m["payload"] = Convert.ToBase64String(payload);
        m["signature"] = Convert.ToBase64String(signature);
        return new JavaScriptSerializer().Serialize(m);
    }

    static void RejectPayload(string label, RSACryptoServiceProvider rsa, string payload) {
        string manifest = MakeManifest(rsa, payload);
        Rejects(label, delegate { AppUpdates.ParseManifest(manifest); });
    }

    static int CountUpdateDirs() {
        string root = AppUpdates.UpdatesRoot();
        return Directory.Exists(root) ? Directory.GetDirectories(root).Length : 0;
    }

    static void SaveConfig(out string url, out string key, out string channel, out string hosts, out bool loop, out int connect, out int rw, out int manifest, out int download, out int redirects, out int maxManifest, out int maxPayload, out long maxPackage, out int maxNotes, out Func<string, string> reader) {
        url = AppUpdates.SettingManifestUrl; key = AppUpdates.SettingPublicKeyXml; channel = AppUpdates.SettingChannel; hosts = AppUpdates.SettingAllowedHosts;
        loop = AppUpdates.SettingAllowLoopbackHttpForTests; connect = AppUpdates.SettingConnectTimeoutMs; rw = AppUpdates.SettingReadWriteTimeoutMs;
        manifest = AppUpdates.SettingManifestTimeoutMs; download = AppUpdates.SettingDownloadTimeoutMs; redirects = AppUpdates.SettingMaxRedirects;
        maxManifest = AppUpdates.SettingMaxManifestBytes; maxPayload = AppUpdates.SettingMaxPayloadBytes; maxPackage = AppUpdates.SettingMaxPackageBytes;
        maxNotes = AppUpdates.SettingMaxNotesLength; reader = AppUpdates.InstallerSignerReader;
    }

    static void RestoreConfig(string url, string key, string channel, string hosts, bool loop, int connect, int rw, int manifest, int download, int redirects, int maxManifest, int maxPayload, long maxPackage, int maxNotes, Func<string, string> reader) {
        AppUpdates.SettingManifestUrl = url; AppUpdates.SettingPublicKeyXml = key; AppUpdates.SettingChannel = channel; AppUpdates.SettingAllowedHosts = hosts;
        AppUpdates.SettingAllowLoopbackHttpForTests = loop; AppUpdates.SettingConnectTimeoutMs = connect; AppUpdates.SettingReadWriteTimeoutMs = rw;
        AppUpdates.SettingManifestTimeoutMs = manifest; AppUpdates.SettingDownloadTimeoutMs = download; AppUpdates.SettingMaxRedirects = redirects;
        AppUpdates.SettingMaxManifestBytes = maxManifest; AppUpdates.SettingMaxPayloadBytes = maxPayload; AppUpdates.SettingMaxPackageBytes = maxPackage;
        AppUpdates.SettingMaxNotesLength = maxNotes; AppUpdates.InstallerSignerReader = reader;
    }

    static void CleanupCreated() {
        for (int i = 0; i < createdFiles.Count; i++) {
            try {
                string file = createdFiles[i];
                string dir = Path.GetDirectoryName(file);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            } catch { }
        }
    }

    public static int Main(string[] args) {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        string url, key, channel, hosts, readerName = null; bool loop; int connect, rw, manifest, download, redirects, maxManifest, maxPayload, maxNotes; long maxPackage; Func<string, string> reader;
        SaveConfig(out url, out key, out channel, out hosts, out loop, out connect, out rw, out manifest, out download, out redirects, out maxManifest, out maxPayload, out maxPackage, out maxNotes, out reader);
        int rc = 0;
        try {
            Run();
            Console.WriteLine("Total " + checks);
        } catch (Exception ex) {
            Console.WriteLine("FAILED: " + ex.ToString());
            rc = 1;
        } finally {
            RestoreConfig(url, key, channel, hosts, loop, connect, rw, manifest, download, redirects, maxManifest, maxPayload, maxPackage, maxNotes, reader);
            CleanupCreated();
        }
        return rc;
    }

    static void Run() {
        // ===== Production configuration and Authenticode trust policy =====
        AppUpdates.SettingAllowLoopbackHttpForTests = false;
        That(AppUpdates.ProductionManifestUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase), "production manifest URL uses HTTPS");
        Uri productionUri = new Uri(AppUpdates.ProductionManifestUrl);
        That(String.Equals(productionUri.Host, "raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase) && productionUri.IsDefaultPort && productionUri.AbsolutePath == "/VestFur/Starpost/main/updates/stable.json", "production manifest URL is the canonical GitHub raw stable.json");
        That(AppUpdates.ProductionChannel == "stable", "production update channel is stable");
        string[] productionHostEntries = AppUpdates.ProductionAllowedHosts.Split(',');
        bool productionHostsOk = productionHostEntries.Length == 3;
        string[] expectedHosts = new string[] { "raw.githubusercontent.com", "github.com", "*.githubusercontent.com" };
        for (int i = 0; i < expectedHosts.Length; i++) {
            bool found = false;
            for (int j = 0; j < productionHostEntries.Length; j++) if (productionHostEntries[j].Trim() == expectedHosts[i]) found = true;
            if (!found) productionHostsOk = false;
        }
        That(productionHostsOk, "production allowed hosts cover GitHub raw and release download endpoints");
        using (RSACryptoServiceProvider productionKey = new RSACryptoServiceProvider()) {
            productionKey.FromXmlString(AppUpdates.ProductionPublicKeyXml);
            RSAParameters productionParameters = productionKey.ExportParameters(false);
            That(productionParameters.Modulus != null && productionParameters.Modulus.Length == 384 && productionParameters.Exponent != null && productionParameters.Exponent.Length > 0 && productionParameters.Exponent.Length <= 8, "production RSA public key parses as RSA-3072");
        }
        That(AppUpdates.ConfigurationProblem() == null && AppUpdates.IsConfigured, "production update configuration is complete and valid");

        AppUpdates.SettingManifestUrl = "http://raw.githubusercontent.com/VestFur/Starpost/main/updates/stable.json";
        string configProblem = AppUpdates.ConfigurationProblem();
        That(configProblem != null && !AppUpdates.IsConfigured && configProblem.Contains("HTTPS"), "non-HTTPS manifest URL is rejected by configuration check");
        AppUpdates.SettingManifestUrl = "https://evil.invalid/updates/stable.json";
        configProblem = AppUpdates.ConfigurationProblem();
        That(configProblem != null && configProblem.Contains("主机"), "manifest host outside allowed list is rejected by configuration check");
        AppUpdates.SettingManifestUrl = AppUpdates.ProductionManifestUrl;
        AppUpdates.SettingAllowedHosts = "https://github.com,*.githubusercontent.com,bad_host!";
        configProblem = AppUpdates.ConfigurationProblem();
        That(configProblem != null && configProblem.Contains("主机列表"), "malformed allowed hosts entry is rejected by configuration check");
        AppUpdates.SettingAllowedHosts = AppUpdates.ProductionAllowedHosts;
        AppUpdates.SettingPublicKeyXml = "<RSAKeyValue><Modulus>not-base64!</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        configProblem = AppUpdates.ConfigurationProblem();
        That(configProblem != null && configProblem.Contains("公钥"), "malformed public key XML is rejected by configuration check");
        AppUpdates.SettingPublicKeyXml = "<RSAKeyValue><Modulus>AAAA</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        configProblem = AppUpdates.ConfigurationProblem();
        That(configProblem != null && configProblem.Contains("强度不足"), "weak public key is rejected by configuration check");
        AppUpdates.SettingPublicKeyXml = AppUpdates.ProductionPublicKeyXml;

        AppUpdates.SettingManifestUrl = ""; AppUpdates.SettingPublicKeyXml = ""; AppUpdates.SettingChannel = ""; AppUpdates.SettingAllowedHosts = "";
        That(AppUpdates.ConfigurationProblem() != null && !AppUpdates.IsConfigured, "empty update configuration reports not configured");
        RejectsWith("unconfigured update check gives clear message", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "尚未配置");
        AppUpdates.SettingManifestUrl = AppUpdates.ProductionManifestUrl; AppUpdates.SettingPublicKeyXml = AppUpdates.ProductionPublicKeyXml;
        AppUpdates.SettingChannel = AppUpdates.ProductionChannel; AppUpdates.SettingAllowedHosts = AppUpdates.ProductionAllowedHosts;
        That(AppUpdates.ConfigurationProblem() == null && AppUpdates.IsConfigured, "production update configuration restored after negative checks");

        That(AppUpdates.IsAllowedAuthenticodeTrust(0), "allowed Authenticode trust result 0 (valid signature)");
        That(AppUpdates.IsAllowedAuthenticodeTrust(unchecked((int)0x800B0109)), "allowed Authenticode trust result 0x800B0109 (CERT_E_UNTRUSTEDROOT)");
        That(AppUpdates.IsAllowedAuthenticodeTrust(-2146762487), "allowed Authenticode trust result decimal -2146762487");
        int[] rejectedTrustCodes = new int[] { -1, 1, unchecked((int)0x800B0100), unchecked((int)0x80096010), unchecked((int)0x800B010A), unchecked((int)0x800B0101), unchecked((int)0x800B010C), unchecked((int)0x800B0111), unchecked((int)0x800B0004), unchecked((int)0x800B0003), unchecked((int)0x800B0001), unchecked((int)0x800B010F), unchecked((int)0x800B010D), unchecked((int)0x800B0108), unchecked((int)0x80004005), unchecked((int)0x80070005) };
        for (int i = 0; i < rejectedTrustCodes.Length; i++) {
            int code = rejectedTrustCodes[i];
            That(!AppUpdates.IsAllowedAuthenticodeTrust(code), "rejected Authenticode HRESULT 0x" + ((uint)code).ToString("X8"));
        }

        using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(2048))
        using (TestServer server = new TestServer()) {
            string publicXml = rsa.ToXmlString(false);
            string baseUrl = "http://127.0.0.1:" + server.Port;
            byte[] package = Encoding.UTF8.GetBytes("starpost-test-installer-payload-3.5.0-" + new string('x', 96));
            string packageSha = Sha256Hex(package);
            string signerSha = Sha256Hex(Encoding.UTF8.GetBytes("starpost-test-signing-cert-not-production"));
            Routes routes = new Routes();
            routes.Package = package;
            server.Handler = BuildRoutes(routes);

            AppUpdates.SettingManifestUrl = baseUrl + "/manifest.json";
            AppUpdates.SettingPublicKeyXml = publicXml;
            AppUpdates.SettingChannel = "stable";
            AppUpdates.SettingAllowedHosts = "127.0.0.1";
            AppUpdates.SettingAllowLoopbackHttpForTests = true;
            AppUpdates.SettingConnectTimeoutMs = 4000;
            AppUpdates.SettingReadWriteTimeoutMs = 4000;
            AppUpdates.SettingManifestTimeoutMs = 6000;
            AppUpdates.SettingDownloadTimeoutMs = 15000;
            That(AppUpdates.DownloadTimeoutMs(package.Length) == 15000 && AppUpdates.DownloadTimeoutMs(512L * 1024 * 1024) > 3600000, "download total timeout scales for large packages");
            AppUpdates.InstallerSignerReader = delegate(string path) { return signerSha; };

            string basePayload = BuildPayload("3.5.0", "stable", baseUrl + "/package.exe", packageSha, signerSha, package.Length, "测试更新说明（离线夹具）。", "2027-01-01T00:00:00Z");
            string validManifest = MakeManifest(rsa, basePayload);
            routes.Manifest = Encoding.UTF8.GetBytes(validManifest);

            // ===== Manifest parsing and RSA signature =====\
            UpdateInfo parsed = AppUpdates.ParseManifest(validManifest);
            That(parsed.Version == "3.5.0" && parsed.Channel == "stable" && parsed.Url == baseUrl + "/package.exe" && parsed.Sha256 == packageSha && parsed.SignerSha256 == signerSha && parsed.Size == package.Length, "valid signed manifest parses all fields");
            That(parsed.Notes == "测试更新说明（离线夹具）。", "manifest notes parsed");
            That(parsed.PublishedAt.UtcDateTime == new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), "manifest published time parsed as UTC");
            That(AppUpdates.CompareVersions("3.5.0", "3.4.0") > 0 && AppUpdates.CompareVersions("3.4.0.0", "3.4") == 0 && AppUpdates.CompareVersions("3.4.0", "3.5.0") < 0, "version comparison is numeric and pads missing parts");

            Dictionary<string, object> tampered = Map(validManifest);
            tampered["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Mutate(basePayload, "version", "9.9.9")));
            RejectsWith("tampered payload fails RSA verification", delegate { AppUpdates.ParseManifest(new JavaScriptSerializer().Serialize(tampered)); }, "签名");

            using (RSACryptoServiceProvider other = new RSACryptoServiceProvider(2048)) {
                string wrongKeyManifest = MakeManifest(other, basePayload);
                RejectsWith("manifest signed by another key is rejected", delegate { AppUpdates.ParseManifest(wrongKeyManifest); }, "签名");
            }

            AppUpdates.SettingPublicKeyXml = rsa.ToXmlString(true);
            RejectsWith("private key in public-key setting is rejected", delegate { AppUpdates.ParseManifest(validManifest); }, "公钥");
            AppUpdates.SettingPublicKeyXml = publicXml;
            using (RSACryptoServiceProvider weak = new RSACryptoServiceProvider(1024)) {
                AppUpdates.SettingPublicKeyXml = weak.ToXmlString(false);
                RejectsWith("RSA key below 2048 bits is rejected", delegate { AppUpdates.ParseManifest(validManifest); }, "强度不足");
                AppUpdates.SettingPublicKeyXml = publicXml;
            }

            string[] requiredFields = new string[] { "version", "channel", "url", "sha256", "signerSha256", "size", "notes", "publishedAt" };
            for (int i = 0; i < requiredFields.Length; i++) RejectPayload("missing field rejected: " + requiredFields[i], rsa, RemoveField(basePayload, requiredFields[i]));

            RejectPayload("version with prefix rejected", rsa, Mutate(basePayload, "version", "v3.5.0"));
            RejectPayload("version with five parts rejected", rsa, Mutate(basePayload, "version", "3.5.0.0.0"));
            RejectPayload("channel mismatch rejected", rsa, Mutate(basePayload, "channel", "beta"));
            RejectPayload("channel bad characters rejected", rsa, Mutate(basePayload, "channel", "BETA!"));
            RejectPayload("short sha256 rejected", rsa, Mutate(basePayload, "sha256", new string('a', 63)));
            RejectPayload("non-hex sha256 rejected", rsa, Mutate(basePayload, "sha256", new string('g', 64)));
            RejectPayload("short signerSha256 rejected", rsa, Mutate(basePayload, "signerSha256", new string('a', 63)));
            RejectPayload("size zero rejected", rsa, Mutate(basePayload, "size", 0));
            RejectPayload("size negative rejected", rsa, Mutate(basePayload, "size", -1));
            RejectPayload("size beyond 512 MiB rejected", rsa, Mutate(basePayload, "size", 600000000));
            RejectPayload("fractional size rejected", rsa, Mutate(basePayload, "size", 1.5));
            RejectPayload("string size rejected", rsa, Mutate(basePayload, "size", "123"));
            RejectPayload("notes beyond limit rejected", rsa, Mutate(basePayload, "notes", new string('a', 4001)));
            RejectPayload("invalid publishedAt rejected", rsa, Mutate(basePayload, "publishedAt", "not-a-date"));
            RejectPayload("url without installer extension rejected", rsa, Mutate(basePayload, "url", baseUrl + "/package"));
            RejectPayload("url with text extension rejected", rsa, Mutate(basePayload, "url", baseUrl + "/package.txt"));
            RejectPayload("url with userinfo rejected", rsa, Mutate(basePayload, "url", "https://user@127.0.0.1/package.exe"));
            RejectPayload("url host not in whitelist rejected", rsa, Mutate(basePayload, "url", "https://evil.invalid/package.exe"));
            AppUpdates.SettingAllowLoopbackHttpForTests = false;
            RejectsWith("loopback HTTP payload rejected unless test switch is on", delegate { AppUpdates.ParseManifest(MakeManifest(rsa, basePayload)); }, "HTTPS");
            AppUpdates.SettingAllowLoopbackHttpForTests = true;
            RejectPayload("payload with invalid JSON rejected", rsa, "{not json");

            Dictionary<string, object> wrongOuter = Map(validManifest); wrongOuter["format"] = "starpost-update-v2";
            Rejects("unsupported wrapper format rejected", delegate { AppUpdates.ParseManifest(new JavaScriptSerializer().Serialize(wrongOuter)); });
            Dictionary<string, object> badPayloadB64 = Map(validManifest); badPayloadB64["payload"] = "@@@";
            Rejects("invalid base64 payload rejected", delegate { AppUpdates.ParseManifest(new JavaScriptSerializer().Serialize(badPayloadB64)); });
            Dictionary<string, object> badSigB64 = Map(validManifest); badSigB64["signature"] = "@@@";
            Rejects("invalid base64 signature rejected", delegate { AppUpdates.ParseManifest(new JavaScriptSerializer().Serialize(badSigB64)); });
            Dictionary<string, object> shortSig = Map(validManifest); byte[] sig = Convert.FromBase64String((string)shortSig["signature"]); byte[] cut = new byte[sig.Length - 1]; Array.Copy(sig, cut, cut.Length); shortSig["signature"] = Convert.ToBase64String(cut);
            RejectsWith("truncated signature rejected", delegate { AppUpdates.ParseManifest(new JavaScriptSerializer().Serialize(shortSig)); }, "签名");

            // ===== CheckForUpdate over loopback =====\
            UpdateInfo info = AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None);
            That(info != null && info.Version == "3.5.0", "CheckForUpdate returns newer version");
            That(AppUpdates.CheckForUpdate("3.5.0", CancellationToken.None) == null, "same version reports up to date");
            That(AppUpdates.CheckForUpdate("3.5.0.0", CancellationToken.None) == null, "same four-part version reports up to date");
            That(AppUpdates.CheckForUpdate("9.9", CancellationToken.None) == null, "older manifest is not offered as update");

            AppUpdates.SettingAllowLoopbackHttpForTests = false;
            RejectsWith("manifest URL must be HTTPS unless test switch is on", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "HTTPS");
            AppUpdates.SettingAllowLoopbackHttpForTests = true;
            string savedHosts = AppUpdates.SettingAllowedHosts; AppUpdates.SettingAllowedHosts = "updates.example.com";
            RejectsWith("manifest host outside whitelist rejected", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "主机列表");
            AppUpdates.SettingAllowedHosts = savedHosts;

            AppUpdates.SettingManifestUrl = baseUrl + "/redirect/ok";
            That(AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None) != null, "single whitelisted redirect accepted");
            AppUpdates.SettingManifestUrl = baseUrl + "/redirect/chain/1";
            That(AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None) != null, "three redirects accepted at limit");
            AppUpdates.SettingManifestUrl = baseUrl + "/redirect/long/1";
            RejectsWith("fourth redirect rejected", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "跳转次数");
            AppUpdates.SettingManifestUrl = baseUrl + "/redirect/evil";
            RejectsWith("redirect to host outside whitelist rejected", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "主机列表");
            AppUpdates.SettingManifestUrl = baseUrl + "/redirect/port";
            RejectsWith("redirect to non-default HTTPS port rejected", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "默认 HTTPS 端口");
            AppUpdates.SettingManifestUrl = baseUrl + "/redirect/bad";
            RejectsWith("redirect to non-HTTP scheme rejected", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "HTTPS");
            AppUpdates.SettingManifestUrl = baseUrl + "/redirect/missing";
            RejectsWith("redirect without Location rejected", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "重定向");
            AppUpdates.SettingManifestUrl = baseUrl + "/notfound";
            RejectsWith("HTTP 404 is reported clearly", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "HTTP 404");
            AppUpdates.SettingManifestUrl = baseUrl + "/too-large";
            RejectsWith("manifest with oversized Content-Length rejected", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "大小限制");
            AppUpdates.SettingManifestUrl = baseUrl + "/too-large-stream";
            RejectsWith("manifest stream beyond size limit rejected", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "大小限制");
            AppUpdates.SettingManifestUrl = baseUrl + "/manifest.json";

            int oldConnect = AppUpdates.SettingConnectTimeoutMs, oldManifest = AppUpdates.SettingManifestTimeoutMs;
            AppUpdates.SettingConnectTimeoutMs = 250; AppUpdates.SettingManifestTimeoutMs = 500;
            AppUpdates.SettingManifestUrl = baseUrl + "/hang";
            Stopwatch watch = Stopwatch.StartNew();
            RejectsWith("hung manifest request times out promptly", delegate { AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None); }, "超时");
            watch.Stop();
            That(watch.ElapsedMilliseconds < 1400, "manifest timeout returned before slow server reply (" + watch.ElapsedMilliseconds + " ms)");
            AppUpdates.SettingConnectTimeoutMs = oldConnect; AppUpdates.SettingManifestTimeoutMs = oldManifest; AppUpdates.SettingManifestUrl = baseUrl + "/manifest.json";

            // ===== Download, hash, Windows signature, certificate fingerprint =====\
            string happyPath = AppUpdates.DownloadAndVerify(info, CancellationToken.None, null);
            createdFiles.Add(happyPath);
            That(File.Exists(happyPath) && File.ReadAllBytes(happyPath).Length == package.Length, "download writes package of declared size");
            That(happyPath.StartsWith(Path.GetFullPath(AppUpdates.UpdatesRoot()), StringComparison.OrdinalIgnoreCase) && happyPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "download stays in updater temp cache with allowed extension");
            That(!AppUpdates.IsDownloading, "download flag cleared after success");

            ProcessStartInfo psi = AppUpdates.PrepareInstallerLaunch(info, happyPath);
            That(psi.UseShellExecute && psi.Arguments == "" && psi.FileName == happyPath, "installer launch uses shell open with no silent arguments");
            RejectsWith("installer path outside updater cache rejected", delegate { AppUpdates.PrepareInstallerLaunch(info, Path.Combine(Path.GetTempPath(), "outside-update.exe")); }, "缓存目录");
            File.AppendAllText(happyPath, "x");
            RejectsWith("modified package rejected again before launch", delegate { AppUpdates.PrepareInstallerLaunch(info, happyPath); }, "大小");

            List<long[]> progress = new List<long[]>();
            Routes routes2 = routes;
            string progressPath = AppUpdates.DownloadAndVerify(info, CancellationToken.None, delegate(long done, long total) { progress.Add(new long[] { done, total }); });
            createdFiles.Add(progressPath);
            That(progress.Count > 0 && progress[progress.Count - 1][0] == package.Length && progress[progress.Count - 1][1] == package.Length, "download progress reaches full size");

            // download started from a whitelisted redirect
            routes.Manifest = Encoding.UTF8.GetBytes(MakeManifest(rsa, BuildPayload("3.5.1", "stable", baseUrl + "/pkg-redirect.exe", packageSha, signerSha, package.Length, "redirect", "2027-01-02T00:00:00Z")));
            UpdateInfo redirectInfo = AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None);
            string redirectPath = AppUpdates.DownloadAndVerify(redirectInfo, CancellationToken.None, null);
            createdFiles.Add(redirectPath);
            That(File.ReadAllBytes(redirectPath).Length == package.Length, "download follows whitelisted redirect");

            // GitHub release links redirect to CDN URLs without the installer suffix.
            routes.Manifest = Encoding.UTF8.GetBytes(MakeManifest(rsa, BuildPayload("3.5.6", "stable", baseUrl + "/pkg-redirect-noext.exe", packageSha, signerSha, package.Length, "redirect without suffix", "2027-01-02T00:00:00Z")));
            UpdateInfo noExtRedirectInfo = AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None);
            string noExtRedirectPath = AppUpdates.DownloadAndVerify(noExtRedirectInfo, CancellationToken.None, null);
            createdFiles.Add(noExtRedirectPath);
            That(File.ReadAllBytes(noExtRedirectPath).Length == package.Length, "whitelisted package redirect without installer suffix accepted");
            That(noExtRedirectPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "redirected package keeps installer suffix from signed manifest");

            // package redirect outside whitelist
            routes.Manifest = Encoding.UTF8.GetBytes(MakeManifest(rsa, BuildPayload("3.5.2", "stable", baseUrl + "/pkg-redirect-evil.exe", packageSha, signerSha, package.Length, "evil redirect", "2027-01-02T00:00:00Z")));
            UpdateInfo evilRedirectInfo = AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None);
            int beforeEvil = CountUpdateDirs();
            RejectsWith("package redirect outside whitelist rejected", delegate { AppUpdates.DownloadAndVerify(evilRedirectInfo, CancellationToken.None, null); }, "主机列表");
            That(CountUpdateDirs() == beforeEvil, "rejected package redirect leaves no temp directory");

            // wrong sha256 after download
            string otherSha = Sha256Hex(Encoding.UTF8.GetBytes("different-content"));
            routes.Manifest = Encoding.UTF8.GetBytes(MakeManifest(rsa, BuildPayload("3.5.3", "stable", baseUrl + "/package.exe", otherSha, signerSha, package.Length, "bad hash", "2027-01-02T00:00:00Z")));
            UpdateInfo badHashInfo = AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None);
            int beforeBadHash = CountUpdateDirs();
            RejectsWith("package SHA-256 mismatch rejected", delegate { AppUpdates.DownloadAndVerify(badHashInfo, CancellationToken.None, null); }, "SHA-256");
            That(CountUpdateDirs() == beforeBadHash && !AppUpdates.IsDownloading, "SHA-256 failure removes temp file and clears flag");

            // declared size mismatch
            routes.Manifest = Encoding.UTF8.GetBytes(MakeManifest(rsa, BuildPayload("3.5.4", "stable", baseUrl + "/package.exe", packageSha, signerSha, package.Length + 1, "bad size", "2027-01-02T00:00:00Z")));
            UpdateInfo badSizeInfo = AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None);
            int beforeBadSize = CountUpdateDirs();
            RejectsWith("package size mismatch rejected", delegate { AppUpdates.DownloadAndVerify(badSizeInfo, CancellationToken.None, null); }, "大小");
            That(CountUpdateDirs() == beforeBadSize, "size failure removes temp file");

            // signer certificate fingerprint mismatch and missing signature
            routes.Manifest = Encoding.UTF8.GetBytes(validManifest);
            UpdateInfo normalInfo = AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None);
            AppUpdates.InstallerSignerReader = delegate(string path) { return new string('0', 64); };
            int beforeFinger = CountUpdateDirs();
            RejectsWith("certificate fingerprint mismatch rejected", delegate { AppUpdates.DownloadAndVerify(normalInfo, CancellationToken.None, null); }, "指纹");
            That(CountUpdateDirs() == beforeFinger, "fingerprint failure removes temp file");
            AppUpdates.InstallerSignerReader = delegate(string path) { return null; };
            RejectsWith("missing Windows Authenticode signature rejected", delegate { AppUpdates.DownloadAndVerify(normalInfo, CancellationToken.None, null); }, "数字签名");
            AppUpdates.InstallerSignerReader = delegate(string path) { return signerSha; };

            // real WinVerifyTrust checks (unsigned fake package, signed system binary)
            That(AppUpdates.AuthenticodeSignerSha256(happyPath) == null, "WinVerifyTrust rejects unsigned test package");
            string[] signedCandidates = new string[] { "wintrust.dll", "kernel32.dll", "svchost.exe" };
            string signedName = null, signedPath = null, sysSigner = null;
            for (int i = 0; i < signedCandidates.Length; i++) {
                string candidate = Path.Combine(Environment.SystemDirectory, signedCandidates[i]);
                if (!File.Exists(candidate)) continue;
                string hash = AppUpdates.AuthenticodeSignerSha256(candidate);
                if (hash != null && hash.Length == 64) { signedName = signedCandidates[i]; signedPath = candidate; sysSigner = hash; break; }
            }
            That(sysSigner != null && sysSigner.Length == 64, "WinVerifyTrust accepts a Windows-signed system binary (" + signedName + ")");
            That(sysSigner == sysSigner.ToLowerInvariant(), "certificate SHA-256 is lowercase hex");

            // A real signed package through DownloadAndVerify, plus a mismatched pinned certificate.
            routes.SignedPackage = File.ReadAllBytes(signedPath);
            AppUpdates.InstallerSignerReader = AppUpdates.AuthenticodeSignerSha256;
            string sysPackageSha = Sha256Hex(routes.SignedPackage);
            UpdateInfo sysInfo = AppUpdates.ParseManifest(MakeManifest(rsa, BuildPayload("3.5.7", "stable", baseUrl + "/signed.exe", sysPackageSha, sysSigner, routes.SignedPackage.Length, "Windows signed system binary fixture", "2027-01-04T00:00:00Z")));
            string sysDownload = AppUpdates.DownloadAndVerify(sysInfo, CancellationToken.None, null);
            createdFiles.Add(sysDownload);
            That(File.Exists(sysDownload), "Windows-signed package downloads and verifies with real Authenticode");
            UpdateInfo sysWrong = AppUpdates.ParseManifest(MakeManifest(rsa, BuildPayload("3.5.7", "stable", baseUrl + "/signed.exe", sysPackageSha, new string('0', 64), routes.SignedPackage.Length, "wrong pinned certificate", "2027-01-04T00:00:00Z")));
            RejectsWith("real signed package with different pinned certificate is rejected", delegate { AppUpdates.DownloadAndVerify(sysWrong, CancellationToken.None, null); }, "指纹");

            // Real self-signed fixture: WinVerifyTrust reports 0x800B0109, yet the certificate pin must still match.
            string untrustedPath = Environment.GetEnvironmentVariable("STARPOST_UPDATE_TEST_UNTRUSTED_FILE");
            string untrustedSigner = Environment.GetEnvironmentVariable("STARPOST_UPDATE_TEST_UNTRUSTED_SIGNER");
            That(!String.IsNullOrEmpty(untrustedPath) && File.Exists(untrustedPath) && !String.IsNullOrEmpty(untrustedSigner), "untrusted-root Authenticode fixture is provided");
            if (!String.IsNullOrEmpty(untrustedPath) && File.Exists(untrustedPath)) {
                int untrustedTrust = AppUpdates.VerifyEmbeddedSignature(untrustedPath);
                That(untrustedTrust == unchecked((int)0x800B0109), "WinVerifyTrust reports untrusted root 0x800B0109 for the self-signed fixture (actual " + untrustedTrust + ")");
                string realUntrustedSigner = AppUpdates.AuthenticodeSignerSha256(untrustedPath);
                That(realUntrustedSigner != null && realUntrustedSigner.Length == 64 && String.Equals(realUntrustedSigner, untrustedSigner, StringComparison.OrdinalIgnoreCase), "untrusted-root fixture yields its certificate SHA-256 after WinVerifyTrust digest checks");
                routes.SignedPackage = File.ReadAllBytes(untrustedPath);
                string untrustedSha = Sha256Hex(routes.SignedPackage);
                UpdateInfo fixtureInfo = AppUpdates.ParseManifest(MakeManifest(rsa, BuildPayload("3.5.8", "stable", baseUrl + "/signed.exe", untrustedSha, realUntrustedSigner, routes.SignedPackage.Length, "untrusted root fixture", "2027-01-04T00:00:00Z")));
                string fixtureDownload = AppUpdates.DownloadAndVerify(fixtureInfo, CancellationToken.None, null);
                createdFiles.Add(fixtureDownload);
                That(File.Exists(fixtureDownload), "untrusted-root signed package is accepted after certificate SHA-256 matches manifest");
                UpdateInfo fixtureWrong = AppUpdates.ParseManifest(MakeManifest(rsa, BuildPayload("3.5.8", "stable", baseUrl + "/signed.exe", untrustedSha, new string('0', 64), routes.SignedPackage.Length, "untrusted root wrong signer", "2027-01-04T00:00:00Z")));
                RejectsWith("untrusted-root signed package with wrong certificate fingerprint is rejected", delegate { AppUpdates.DownloadAndVerify(fixtureWrong, CancellationToken.None, null); }, "指纹");

                string corruptPath = Path.Combine(Path.GetTempPath(), "StarpostUntrusted-corrupt-" + Guid.NewGuid().ToString("N") + ".exe");
                try {
                    byte[] corruptBytes = (byte[])routes.SignedPackage.Clone();
                    corruptBytes[corruptBytes.Length / 2] ^= 0x5A;
                    File.WriteAllBytes(corruptPath, corruptBytes);
                    int corruptTrust = AppUpdates.VerifyEmbeddedSignature(corruptPath);
                    That(corruptTrust != 0 && !AppUpdates.IsAllowedAuthenticodeTrust(corruptTrust), "corrupted signed content yields a non-allowed WinVerifyTrust HRESULT (actual " + corruptTrust + ")");
                    That(AppUpdates.AuthenticodeSignerSha256(corruptPath) == null, "corrupted signed content is rejected by AuthenticodeSignerSha256");
                    string corruptSha = Sha256Hex(corruptBytes);
                    routes.SignedPackage = corruptBytes;
                    UpdateInfo corruptInfo = AppUpdates.ParseManifest(MakeManifest(rsa, BuildPayload("3.5.9", "stable", baseUrl + "/signed.exe", corruptSha, realUntrustedSigner, corruptBytes.Length, "corrupted signed package", "2027-01-04T00:00:00Z")));
                    RejectsWith("package with valid hash but corrupted Authenticode signature is rejected", delegate { AppUpdates.DownloadAndVerify(corruptInfo, CancellationToken.None, null); }, "数字签名");
                    routes.SignedPackage = File.ReadAllBytes(untrustedPath);
                } finally { try { File.Delete(corruptPath); } catch { } }
            }

            // concurrent download guard and cancellation cleanup
            AppUpdates.InstallerSignerReader = delegate(string path) { return signerSha; };
            routes.Manifest = Encoding.UTF8.GetBytes(MakeManifest(rsa, BuildPayload("3.5.5", "stable", baseUrl + "/slow.exe", packageSha, signerSha, package.Length, "slow", "2027-01-02T00:00:00Z")));
            UpdateInfo slowInfo = AppUpdates.CheckForUpdate("3.4.0", CancellationToken.None);
            int beforeSlow = CountUpdateDirs();
            routes.HalfSent.Reset(); routes.ReleaseSlow.Reset();
            using (CancellationTokenSource cts = new CancellationTokenSource()) {
                Task<string> slowTask = Task.Run<string>(delegate { return AppUpdates.DownloadAndVerify(slowInfo, cts.Token, null); });
                That(routes.HalfSent.Wait(5000), "slow download reached half of body");
                That(AppUpdates.IsDownloading, "IsDownloading is true during active download");
                RejectsWith("second download rejected while first is active", delegate { AppUpdates.DownloadAndVerify(slowInfo, CancellationToken.None, null); }, "已有更新正在下载");
                cts.Cancel();
                routes.ReleaseSlow.Set();
                bool canceled = false;
                try { slowTask.Wait(6000); } catch (AggregateException agg) { canceled = agg.InnerException is OperationCanceledException; }
                That(canceled, "cancelled in-flight download ends with OperationCanceledException");
                That(!AppUpdates.IsDownloading && CountUpdateDirs() == beforeSlow, "cancelled download clears flag and temp directory");
            }
        }
    }

    static Action<NetworkStream, string> BuildRoutes(Routes routes) {
        return delegate(NetworkStream stream, string path) {
            if (path == "/manifest.json") { Respond(stream, 200, "application/json", routes.Manifest); return; }
            if (path == "/too-large") { RespondDeclaredOnly(stream, 200, 300000); return; }
            if (path == "/too-large-stream") { RespondNoLength(stream, Encoding.ASCII.GetBytes(new string('x', 300000))); return; }
            if (path == "/notfound") { Respond(stream, 404, "application/json", new byte[0]); return; }
            if (path == "/hang") { Thread.Sleep(1800); try { Respond(stream, 200, "application/json", routes.Manifest ?? new byte[] { 123, 125 }); } catch { } return; }
            if (path == "/redirect/ok") { Redirect(stream, "/manifest.json"); return; }
            if (path.StartsWith("/redirect/chain/", StringComparison.Ordinal)) { int n = Int32.Parse(path.Substring("/redirect/chain/".Length)); Redirect(stream, n < 3 ? "/redirect/chain/" + (n + 1) : "/manifest.json"); return; }
            if (path.StartsWith("/redirect/long/", StringComparison.Ordinal)) { int n = Int32.Parse(path.Substring("/redirect/long/".Length)); Redirect(stream, n < 4 ? "/redirect/long/" + (n + 1) : "/manifest.json"); return; }
            if (path == "/redirect/evil") { Redirect(stream, "https://evil.invalid/manifest.json"); return; }
            if (path == "/redirect/port") { Redirect(stream, "https://127.0.0.1:4443/manifest.json"); return; }
            if (path == "/redirect/bad") { Redirect(stream, "ftp://127.0.0.1/manifest.json"); return; }
            if (path == "/redirect/missing") { RespondDeclaredOnly(stream, 302, 0); return; }
            if (path == "/package.exe") { Respond(stream, 200, "application/octet-stream", routes.Package); return; }
            if (path == "/signed.exe") { Respond(stream, 200, "application/octet-stream", routes.SignedPackage); return; }
            if (path == "/pkg-redirect.exe") { Redirect(stream, "/package.exe"); return; }
            if (path == "/pkg-redirect-evil.exe") { Redirect(stream, "https://evil.invalid/package.exe"); return; }
            if (path == "/pkg-redirect-noext.exe") { Redirect(stream, "/package.bin"); return; }
            if (path == "/package.bin") { Respond(stream, 200, "application/octet-stream", routes.Package); return; }
            if (path == "/slow.exe") { RespondSlow(stream, routes.Package, routes.HalfSent, routes.ReleaseSlow); return; }
            Respond(stream, 404, "application/json", new byte[0]);
        };
    }

    static void WriteHead(NetworkStream stream, int status, string contentType, long contentLength, string location) {
        StringBuilder head = new StringBuilder();
        head.Append("HTTP/1.1 ").Append(status).Append(status == 200 ? " OK" : status == 302 ? " Found" : status == 404 ? " Not Found" : " Status").Append("\r\n");
        head.Append("Content-Type: ").Append(contentType).Append("\r\n");
        if (contentLength >= 0) head.Append("Content-Length: ").Append(contentLength).Append("\r\n");
        if (location != null) head.Append("Location: ").Append(location).Append("\r\n");
        head.Append("Connection: close\r\n\r\n");
        byte[] bytes = Encoding.ASCII.GetBytes(head.ToString());
        stream.Write(bytes, 0, bytes.Length);
    }

    static void Respond(NetworkStream stream, int status, string contentType, byte[] body) {
        byte[] data = body ?? new byte[0];
        WriteHead(stream, status, contentType, data.Length, null);
        if (data.Length > 0) stream.Write(data, 0, data.Length);
        stream.Flush();
    }

    static void Redirect(NetworkStream stream, string location) {
        WriteHead(stream, 302, "text/plain", 0, location);
        stream.Flush();
    }

    static void RespondDeclaredOnly(NetworkStream stream, int status, long declared) {
        WriteHead(stream, status, "application/json", declared, null);
        stream.Flush();
    }

    static void RespondNoLength(NetworkStream stream, byte[] body) {
        WriteHead(stream, 200, "application/json", -1, null);
        stream.Write(body, 0, body.Length);
        stream.Flush();
    }

    static void RespondSlow(NetworkStream stream, byte[] body, ManualResetEventSlim halfSent, ManualResetEventSlim release) {
        WriteHead(stream, 200, "application/octet-stream", body.Length, null);
        int half = body.Length / 2;
        stream.Write(body, 0, half);
        stream.Flush();
        halfSent.Set();
        release.Wait(4000);
        stream.Write(body, half, body.Length - half);
        stream.Flush();
    }

    sealed class Routes {
        public byte[] Manifest;
        public byte[] Package;
        public byte[] SignedPackage;
        public readonly ManualResetEventSlim HalfSent = new ManualResetEventSlim(false);
        public readonly ManualResetEventSlim ReleaseSlow = new ManualResetEventSlim(false);
    }

    sealed class TestServer : IDisposable {
        readonly TcpListener listener;
        readonly Thread thread;
        volatile bool stopped;
        public Action<NetworkStream, string> Handler;
        public int Port { get; private set; }

        public TestServer() {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            thread = new Thread(AcceptLoop);
            thread.IsBackground = true;
            thread.Start();
        }

        void AcceptLoop() {
            while (!stopped) {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); } catch (Exception) { break; }
                ThreadPool.QueueUserWorkItem(delegate(object state) { Serve((TcpClient)state); }, client);
            }
        }

        void Serve(TcpClient client) {
            try {
                using (client) {
                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 5000;
                    NetworkStream stream = client.GetStream();
                    string path = ReadPath(stream);
                    if (path == null) return;
                    Action<NetworkStream, string> handler = Handler;
                    if (handler != null) handler(stream, path);
                }
            } catch (Exception) { }
        }

        static string ReadPath(NetworkStream stream) {
            byte[] buffer = new byte[8192];
            int total = 0;
            while (total < buffer.Length) {
                int n = stream.Read(buffer, total, buffer.Length - total);
                if (n <= 0) break;
                total += n;
                string text = Encoding.ASCII.GetString(buffer, 0, total);
                int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end < 0) continue;
                int lineEnd = text.IndexOf("\r\n", StringComparison.Ordinal);
                if (lineEnd < 0) return null;
                string[] parts = text.Substring(0, lineEnd).Split(' ');
                if (parts.Length < 2) return null;
                string target = parts[1];
                int q = target.IndexOf('?');
                return q >= 0 ? target.Substring(0, q) : target;
            }
            return null;
        }

        public void Dispose() {
            stopped = true;
            try { listener.Stop(); } catch { }
        }
    }
}
}
