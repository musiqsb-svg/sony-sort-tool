// 새 버전 확인·내려받기 테스트 (화면 없이 Updater만)
//   UpdaterTest.exe            인터넷 없이: 릴리스 주소·버전·파일 지문 읽기, zip에서 설치 파일 꺼내기
//   UpdaterTest.exe --online   실제 릴리스로: 가장 새 버전 확인 → 내려받기 → 파일 지문 확인 (설치 파일은 실행하지 않음)
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SonySortTool
{
    static class UpdaterTest
    {
        static int failures;
        static string temp;

        static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            temp = Path.Combine(Path.GetTempPath(), Product.Id + "UpdaterTest_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temp);
            Updater.TempDir = Path.Combine(temp, "download");    // 실제 내려받기 폴더(%TEMP%)를 쓰지 않음
            try {
                if (args.Length == 1 && args[0] == "--online") Online();
                else { Tags(); Versions(); Hashes(); Unpack(); }
            } finally {
                try { Directory.Delete(temp, true); } catch (Exception) { }
            }
            Console.WriteLine(failures == 0 ? "\n새 버전 확인 테스트 통과" : "\n실패 " + failures + "개");
            return failures;
        }

        // ── 인터넷 없이 ───────────────────────────────────────────

        static void Tags()
        {
            Console.WriteLine("[릴리스 주소에서 버전 읽기]");
            string home = Updater.Home;
            Check(Updater.ParseTag(home + "/releases/tag/v1.5") == "1.5", "…/releases/tag/v1.5 → 1.5");
            Check(Updater.ParseTag(home + "/releases/tag/v2.0.1") == "2.0.1", "세 자리 버전");
            Check(Updater.ParseTag(home + "/releases") == null, "릴리스가 없는 저장소 (…/releases)");
            Check(Updater.ParseTag("https://github.com/someone/other/releases/tag/v9.9") == null, "다른 저장소의 주소는 받지 않음");
            Check(Updater.ParseTag(home + "/releases/tag/v1.5/../x") == null, "버전 뒤에 다른 글자가 붙은 주소는 받지 않음");
            Check(Updater.ParseTag(home + "/releases/tag/vbeta") == null && Updater.ParseTag(null) == null, "버전이 아닌 태그 · 주소 없음");
        }

        static void Versions()
        {
            Console.WriteLine("[새 버전인지]");
            Check(Updater.IsNewer("1.5", "1.4"), "1.5 > 1.4");
            Check(Updater.IsNewer("1.10", "1.9"), "1.10 > 1.9 (글자 순서로 비교하지 않음)");
            Check(!Updater.IsNewer("1.4", "1.4") && !Updater.IsNewer("1.3", "1.4"), "같은 버전 · 옛 버전은 새 버전이 아님");
            Check(!Updater.IsNewer(null, "1.4") && !Updater.IsNewer("abc", "1.4"), "읽을 수 없는 버전은 새 버전이 아님");
        }

        static void Hashes()
        {
            Console.WriteLine("[SHA256.txt에서 파일 지문 찾기]");
            string zipName = Updater.ZipName("9.9");
            string a = new string('A', 64), b = new string('b', 64);
            string sums = (char)0xFEFF + a + "  " + zipName + "\r\n" + b + "  " + Updater.SetupName + "\r\n";
            Check(Updater.HashFor(sums, zipName) == a, "첫 줄 (BOM 뒤)");
            Check(Updater.HashFor(sums, Updater.SetupName) == b, "한글 파일 이름: " + Updater.SetupName);
            Check(Updater.HashFor(sums, "없는 파일.zip") == null && Updater.HashFor(null, zipName) == null, "없는 파일 · 빈 내용");
            Check(Updater.HashFor("ABCD  " + zipName, zipName) == null, "64자가 아닌 지문은 받지 않음");
        }

        static void Unpack()
        {
            Console.WriteLine("[zip에서 설치 파일 꺼내기]");
            const string version = "9.9";
            byte[] setup = Encoding.UTF8.GetBytes("설치 파일 내용");
            string zip = MakeZip("ok", version, setup);
            string sums = Hash(File.ReadAllBytes(zip)) + "  " + Updater.ZipName(version) + "\r\n" + Hash(setup) + "  " + Updater.SetupName + "\r\n";

            string dir = Dir("out-ok");
            string got = Updater.Unpack(zip, sums, version, dir);
            Check(File.Exists(got) && File.ReadAllBytes(got).SequenceEqual(setup), "지문이 같으면 설치 파일을 꺼냄");
            Check(Path.GetDirectoryName(got) == dir && got.EndsWith(".exe"), "꺼낸 파일: " + Path.GetFileName(got));

            // zip이 배포한 파일과 다름
            string other = MakeZip("changed", version, Encoding.UTF8.GetBytes("바뀐 내용"));
            dir = Dir("out-changed");
            Check(Throws(() => Updater.Unpack(other, sums, version, dir)) && !Directory.EnumerateFiles(dir).Any(), "zip의 지문이 다르면 꺼내지 않음");

            // zip은 같지만 안의 설치 파일 지문이 다름
            string wrong = Hash(File.ReadAllBytes(zip)) + "  " + Updater.ZipName(version) + "\r\n" + new string('0', 64) + "  " + Updater.SetupName + "\r\n";
            dir = Dir("out-wrong");
            Check(Throws(() => Updater.Unpack(zip, wrong, version, dir)) && !Directory.EnumerateFiles(dir).Any(), "설치 파일의 지문이 다르면 꺼낸 파일을 지움");

            // SHA256.txt에 zip이 없음 · zip 안에 설치 파일이 없음
            dir = Dir("out-none");
            Check(Throws(() => Updater.Unpack(zip, Hash(setup) + "  " + Updater.SetupName, version, dir)), "SHA256.txt에 zip의 지문이 없으면 꺼내지 않음");
            string empty = MakeZip("empty", version, null);
            string emptySums = Hash(File.ReadAllBytes(empty)) + "  " + Updater.ZipName(version);
            Check(Throws(() => Updater.Unpack(empty, emptySums, version, dir)), "zip 안에 설치 파일이 없으면 멈춤");
        }

        // ── 실제 릴리스로 (인터넷 필요) ───────────────────────────

        static void Online()
        {
            Console.WriteLine("[실제 릴리스 확인 · 내려받기]  " + Updater.Home);
            string latest = Updater.Latest();
            Check(latest != null, "가장 새 릴리스의 버전: " + (latest ?? "확인하지 못함"));
            if (latest == null) return;
            Console.WriteLine("    이 소스의 버전 " + Product.Version + " → 새 버전 " + (Updater.Check() ?? "없음"));
            string setup = null, error = null;
            try { setup = Updater.Download(latest); } catch (Exception ex) { error = ex.Message; }
            Check(setup != null && new FileInfo(setup).Length > 100 * 1024, "zip을 받고 파일 지문을 확인한 뒤 설치 파일을 꺼냄" + (error != null ? ": " + error : ""));
            Updater.CleanTemp();
            Check(!Directory.Exists(Updater.TempDir), "내려받은 파일 정리");
        }

        // ── 도움 ──────────────────────────────────────────────────

        // 배포 zip과 같은 모양: 설치 파일 · 제거 파일 · 사용 안내. setup이 null이면 설치 파일 없이
        static string MakeZip(string name, string version, byte[] setup)
        {
            string dir = Dir("zip-" + name);
            string zip = Path.Combine(dir, Updater.ZipName(version));
            using (var za = ZipFile.Open(zip, ZipArchiveMode.Create)) {
                if (setup != null) Entry(za, Updater.SetupName, setup);
                Entry(za, Product.Name + " 제거.exe", Encoding.UTF8.GetBytes("제거 파일 내용"));
                Entry(za, "사용 안내.txt", Encoding.UTF8.GetBytes(name));
            }
            return zip;
        }

        static void Entry(ZipArchive za, string name, byte[] bytes)
        {
            using (var s = za.CreateEntry(name).Open()) s.Write(bytes, 0, bytes.Length);
        }

        static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        static string Dir(string name)
        {
            string d = Path.Combine(temp, name);
            Directory.CreateDirectory(d);
            return d;
        }

        static bool Throws(Action a)
        {
            try { a(); return false; } catch (InvalidDataException) { return true; }
        }

        static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  ✔ " : "  ✘ ") + what);
            if (!ok) failures++;
        }
    }
}
