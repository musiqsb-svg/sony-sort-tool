// 새 버전 확인 · 내려받기 (GitHub 릴리스). 화면과 분리: 테스트 프로그램도 이 파일을 그대로 씀
//
//  확인      <Home>/releases/latest 가 넘겨 주는 주소(…/releases/tag/v1.5)에서 버전 번호만 읽음. 사용자·파일 정보는 보내지 않음
//  내려받기  <Home>/releases/download/v<버전>/<ID>-<버전>.zip 과 SHA256.txt
//            zip과 그 안의 설치 파일이 SHA256.txt의 파일 지문과 같을 때만 설치 파일을 꺼냄
//  설치      꺼낸 설치 파일을 /update로 실행. 설치 파일이 프로그램을 닫고, 덮어쓰고, 다시 엶 (setup\Setup.cs)
//
//  - 사용자가 [업데이트]를 눌러야 내려받음. 사용자가 모르는 사이에 프로그램을 바꾸지 않음
//  - 설치한 프로그램만 자동으로 확인함. 설치 없이 실행한 exe는 내려받기 페이지를 엶
//  - 확인하지 못하면(인터넷 없음 등) 아무것도 표시하지 않고 넘어감
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SonySortTool
{
    static class Updater
    {
        // 테스트에서 바꿔 끼움: 릴리스가 있는 주소 · 내려받는 폴더 · 설치 파일에 넘길 인자 · 설치 여부
        internal static string Home = Product.Home;
        internal static string TempDir = Path.Combine(Path.GetTempPath(), Product.Id + "-Update");
        internal static string SetupArgs = "/update";
        internal static bool? InstalledOverride { get; set; }

        const int TimeoutMs = 10000;
        const long MaxZip = 32L * 1024 * 1024;      // 배포 zip은 1MB보다 작음. 이보다 크면 받지 않음
        const string VersionPattern = @"^\d+(\.\d+){1,3}$";

        static Updater()
        {
            // TLS 1.2 (GitHub은 그 아래를 받지 않음)
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception) { }
        }

        public static string PageUrl { get { return Home + "/releases/latest"; } }
        public static string ZipName(string version) { return Product.Id + "-" + version + ".zip"; }
        public static string SetupName { get { return Product.Name + " 설치.exe"; } }
        static string Asset(string version, string file) { return Home + "/releases/download/v" + version + "/" + file; }

        // 설치한 프로그램으로 실행 중인지: [설정 › 앱]에 적힌 설치 위치의 exe
        public static bool Installed
        {
            get {
                if (InstalledOverride.HasValue) return InstalledOverride.Value;
                try {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Product.UninstallKey)) {
                        var at = k == null ? null : k.GetValue("InstallLocation") as string;
                        if (string.IsNullOrWhiteSpace(at)) return false;
                        string me = Path.GetDirectoryName(Assembly.GetEntryAssembly().Location);
                        return string.Equals(at.Trim().TrimEnd('\\'), me.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                    }
                } catch (Exception) { return false; }
            }
        }

        // ── 확인 ──────────────────────────────────────────────────
        // 가장 새 릴리스의 버전 ("1.5"). 확인하지 못했으면 null
        public static string Latest()
        {
            try {
                var req = Request(PageUrl);
                req.Method = "HEAD";
                req.AllowAutoRedirect = false;      // 넘겨 주는 주소만 읽고 따라가지 않음
                using (var res = (HttpWebResponse)req.GetResponse()) return ParseTag(res.Headers["Location"]);
            } catch (Exception) { return null; }
        }

        // 지금 버전보다 새 릴리스가 있으면 그 버전. 없거나 확인하지 못했으면 null
        public static string Check()
        {
            string v = Latest();
            return IsNewer(v, Product.Version) ? v : null;
        }

        // "<Home>/releases/tag/v1.5" → "1.5". 이 저장소의 릴리스 주소가 아니면 null
        internal static string ParseTag(string location)
        {
            if (location == null) return null;
            string prefix = Home + "/releases/tag/v";
            if (!location.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            string v = location.Substring(prefix.Length);
            return Regex.IsMatch(v, VersionPattern) ? v : null;
        }

        // "1.10" > "1.9". 읽을 수 없는 버전은 새 버전으로 보지 않음
        internal static bool IsNewer(string candidate, string current)
        {
            Version a, b;
            return candidate != null && Version.TryParse(candidate, out a) && Version.TryParse(current, out b) && a > b;
        }

        // ── 내려받기 ──────────────────────────────────────────────
        // 새 버전의 zip을 받고, 파일 지문을 확인하고, 설치 파일을 꺼냄. 설치 파일 경로를 돌려줌
        // 문제가 있으면 예외 (메시지는 화면에 그대로 보여 줌)
        public static string Download(string version)
        {
            if (!Regex.IsMatch(version ?? "", VersionPattern)) throw new ArgumentException("버전 번호를 읽을 수 없습니다.");
            string dir = TempDir;
            CleanTemp();
            Directory.CreateDirectory(dir);
            string sums = Encoding.UTF8.GetString(Get(Asset(version, "SHA256.txt"), 64 * 1024));
            string zip = Path.Combine(dir, ZipName(version));
            File.WriteAllBytes(zip, Get(Asset(version, ZipName(version)), MaxZip));
            return Unpack(zip, sums, version, dir);
        }

        // zip과 그 안의 설치 파일이 SHA256.txt(sums)의 파일 지문과 같은지 확인하고, 설치 파일을 dir에 꺼냄
        internal static string Unpack(string zip, string sums, string version, string dir)
        {
            if (!SameHash(HashFor(sums, ZipName(version)), zip))
                throw new InvalidDataException("내려받은 파일이 배포한 파일과 다릅니다.");
            string setup = Path.Combine(dir, Product.Id + "-" + version + "-Setup.exe");
            using (var za = ZipFile.OpenRead(zip)) {
                var entry = za.Entries.FirstOrDefault(e => e.FullName == SetupName);
                if (entry == null) throw new InvalidDataException("내려받은 파일 안에 설치 파일이 없습니다.");
                entry.ExtractToFile(setup, true);
            }
            if (!SameHash(HashFor(sums, SetupName), setup)) {
                try { File.Delete(setup); } catch (Exception) { }
                throw new InvalidDataException("설치 파일이 배포한 파일과 다릅니다.");
            }
            return setup;
        }

        // SHA256.txt에서 그 파일의 지문을 찾음 (한 줄: "<지문 64자>  <파일 이름>"). 없으면 null
        internal static string HashFor(string sums, string file)
        {
            foreach (var raw in (sums ?? "").Split('\n')) {
                var m = Regex.Match(raw.Trim((char)0xFEFF, '\r', ' ', '\t'), @"^([0-9A-Fa-f]{64})\s+(.+)$");
                if (m.Success && m.Groups[2].Value.Trim() == file) return m.Groups[1].Value;
            }
            return null;
        }

        static bool SameHash(string want, string path)
        {
            if (want == null) return false;
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                return want.Equals(BitConverter.ToString(sha.ComputeHash(f)).Replace("-", ""), StringComparison.OrdinalIgnoreCase);
        }

        static HttpWebRequest Request(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = req.ReadWriteTimeout = TimeoutMs;
            req.UserAgent = Product.Id;      // 프로그램 이름만 보냄 (버전·PC 정보 없음)
            req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            return req;
        }

        static byte[] Get(string url, long max)
        {
            using (var res = (HttpWebResponse)Request(url).GetResponse()) {
                if (res.ResponseUri.Scheme != Uri.UriSchemeHttps && !res.ResponseUri.IsLoopback)
                    throw new InvalidDataException("안전하지 않은 주소로 연결되었습니다.");
                if (res.ContentLength > max) throw new InvalidDataException("내려받을 파일이 너무 큽니다.");
                using (var s = res.GetResponseStream())
                using (var m = new MemoryStream()) {
                    var buf = new byte[81920];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) {
                        m.Write(buf, 0, n);
                        if (m.Length > max) throw new InvalidDataException("내려받을 파일이 너무 큽니다.");
                    }
                    return m.ToArray();
                }
            }
        }

        // ── 설치 ──────────────────────────────────────────────────
        // 설치 파일을 업데이트 방식으로 실행. 부른 쪽은 바로 프로그램을 닫음
        // (설치 파일이 프로그램이 닫히기를 기다렸다가 덮어쓰고 다시 엶)
        public static void StartSetup(string setup)
        {
            Process.Start(new ProcessStartInfo(setup, SetupArgs) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setup) });
        }

        // 내려받기 페이지를 브라우저로 엶 (설치 없이 실행한 프로그램 · 내려받지 못했을 때)
        public static void OpenPage() { try { Process.Start(PageUrl); } catch (Exception) { } }

        // 전에 내려받은 파일 정리 (프로그램을 열 때 · 새로 내려받기 전)
        public static void CleanTemp()
        {
            try { if (Directory.Exists(TempDir)) Directory.Delete(TempDir, true); } catch (Exception) { }
        }
    }
}
