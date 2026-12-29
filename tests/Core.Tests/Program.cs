using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using ArtCore.Archive.Core;

namespace ArtCore.Archive.Tests
{
    [AttributeUsage(AttributeTargets.Method)] sealed class TestAttribute : Attribute { }

    static class A
    {
        public static void True(bool v, string what = "") { if (!v) throw new Exception("expected true: " + what); }
        public static void Eq<T>(T expected, T actual, string what = "")
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected <{expected}> got <{actual}> {what}");
        }
        public static void Good(Outcome o, string what = "") { if (!o.Ok) throw new Exception(what + " code " + o.Code + ": " + string.Join(" / ", o.Errors)); }
    }

    /// <summary>The core with the real engine: 7z.exe of third_party on Windows, the 7z of the system on Linux.</summary>
    static class Program
    {
        static string _tmp = "";
        static string Root => Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../../../.."));
        static string Sample(string n) => Path.Combine(Root, "tests", "samples", n);
        static readonly bool Windows = Path.DirectorySeparatorChar == '\\';

        static int Main(string[] args)
        {
            _tmp = Path.Combine(Path.GetTempPath(), "aa test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_tmp);
            AppPaths.Override(Path.Combine(_tmp, "data"));
            if (Windows) Environment.SetEnvironmentVariable("ARTCORE_7Z", Path.Combine(Root, "third_party", "7zip", "7z.exe"));
            Environment.SetEnvironmentVariable("ARTCORE_SFX", Path.Combine(Root, "third_party", "7zip", "7z.sfx"));
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            int pass = 0, fail = 0;
            foreach (var m in typeof(Program).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Where(m => m.GetCustomAttribute<TestAttribute>() != null))
            {
                if (args.Length > 0 && m.Name.IndexOf(args[0], StringComparison.OrdinalIgnoreCase) < 0) continue;
                Loc.SetLanguage("ru");
                try { m.Invoke(null, null); pass++; }
                catch (TargetInvocationException ex) { fail++; Console.WriteLine("FAIL " + m.Name + ": " + ex.InnerException); }
            }
            try { Directory.Delete(_tmp, true); } catch (Exception) { }
            Console.WriteLine($"{pass} passed, {fail} failed");
            return fail == 0 ? 0 : 1;
        }

        static string New(string name) { var d = Path.Combine(_tmp, name); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); return d; }

        /// <summary>A folder with names that are a trouble: Cyrillic, spaces, brackets, an empty folder.</summary>
        static string Tree(string name)
        {
            var d = New(name);
            File.WriteAllText(Path.Combine(d, "readme.txt"), "привет\n");
            Directory.CreateDirectory(Path.Combine(d, "папка с пробелом", "вложенная"));
            Directory.CreateDirectory(Path.Combine(d, "пустая"));
            File.WriteAllText(Path.Combine(d, "папка с пробелом", "файл №1 [x];'a'.txt"), string.Concat(Enumerable.Repeat("строка\n", 5000)));
            var r = new byte[200000];
            new Random(1).NextBytes(r);
            File.WriteAllBytes(Path.Combine(d, "папка с пробелом", "вложенная", "-r.bin"), r);
            return d;
        }

        static string[] Top(string d) => Directory.GetFileSystemEntries(d);

        static void Same(string a, string b)
        {
            string[] rel(string d) => Directory.GetFileSystemEntries(d, "*", SearchOption.AllDirectories).Select(x => x.Substring(d.Length + 1)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            A.Eq(string.Join("|", rel(a)), string.Join("|", rel(b)));
            foreach (var f in rel(a)) if (File.Exists(Path.Combine(a, f))) A.True(File.ReadAllBytes(Path.Combine(a, f)).SequenceEqual(File.ReadAllBytes(Path.Combine(b, f))), f);
        }

        static Listing Open(string file, string? password = null) { A.Good(Engine.List(file, password, out var l), "list " + file); return l; }

        const string Pass = "па роль\"1 %x% & ё";

        [Test] static void CreateListExtract()
        {
            foreach (var f in new[] { "7z", "zip" })
            {
                var src = Tree("src " + f);
                var arc = Path.Combine(New("arc " + f), "мой архив." + f);
                A.Good(Engine.Create(arc, Top(src), new CreateOptions { Format = f }));
                var l = Open(arc);
                A.Eq(f, l.Type); A.True(l.CanChange); A.True(!l.AnyEncrypted);
                A.Eq(3, l.Files);
                var t = Node.Build(l);
                A.Eq(3, t.Count);
                var n = t.Find("папка с пробелом")!;
                A.Eq(2, n.Count); A.Eq(1, n.Folders.Count); A.True(t.Find("пустая") != null, "empty folder");
                A.True(l.Entries.Where(e => !e.IsDir).All(e => e.Ratio > 0 && e.Modified != null));
                var o = New("out " + f);
                A.Good(Engine.Extract(l, o, null, Overwrite.Replace, null));
                Same(src, o);
                // a folder alone, a file alone
                o = New("part " + f);
                A.Good(Engine.Extract(l, o, n.Folders[0].Names(), Overwrite.Replace, null));
                A.Eq("-r.bin", string.Join("|", Directory.GetFiles(o, "*", SearchOption.AllDirectories).Select(Path.GetFileName)));
                A.Good(Engine.Extract(l, o, new[] { n.Files[0].Raw }, Overwrite.Replace, null));
                A.Eq(2, Directory.GetFiles(o, "*", SearchOption.AllDirectories).Length);
                A.Good(Engine.Test(l, null));
            }
        }

        [Test] static void Names7zMayStartWithAnything()
        {
            var d = New("odd");
            foreach (var n in new[] { "@list", "-x", "a b", "100%", "!bang", "zażółć 日本 😀.txt" }) File.WriteAllText(Path.Combine(d, n), n);
            var arc = Path.Combine(New("odd arc"), "-o @x.7z");
            A.Good(Engine.Create(arc, Top(d), new CreateOptions()));
            var l = Open(arc);
            A.Eq(6, l.Files);
            foreach (var e in l.Entries)
            {
                var o = New("odd out");
                A.Good(Engine.Extract(l, o, new[] { e.Raw }, Overwrite.Replace, null), e.Raw);
                A.Eq(e.Raw, File.ReadAllText(Path.Combine(o, e.Raw)));
                A.Eq(1, Directory.GetFiles(o).Length, e.Raw);
            }
        }

        [Test] static void Passwords()
        {
            var src = Tree("psrc");
            var arc = Path.Combine(New("p"), "p.7z");
            A.Good(Engine.Create(arc, Top(src), new CreateOptions { Password = Pass, HideNames = true }));
            var r = Engine.List(arc, null, out var l);
            A.True(r.NeedPassword && !r.WrongPassword, "need"); A.True(l.HeadersEncrypted);
            r = Engine.List(arc, "нет", out l);
            A.True(r.WrongPassword && !r.NeedPassword, "wrong");
            l = Open(arc, Pass);
            A.True(l.HeadersEncrypted, "names were hidden");
            var o = New("pout");
            A.Good(Engine.Extract(l, o, null, Overwrite.Replace, Pass));
            Same(src, o);

            File.Delete(arc);
            A.Good(Engine.Create(arc, Top(src), new CreateOptions { Password = Pass, HideNames = false }));
            l = Open(arc);
            A.True(!l.HeadersEncrypted && l.AnyEncrypted, "names open");
            A.True(Engine.RightPassword(l, Pass), "right"); A.True(!Engine.RightPassword(l, "x"), "not right");
            r = Engine.Extract(l, New("pout2"), null, Overwrite.Replace, null);
            A.True(r.NeedPassword, "extract asks");
            A.True(!Open(arc, Pass).HeadersEncrypted);

            var zip = Path.Combine(_tmp, "p", "p.zip");
            A.Good(Engine.Create(zip, Top(src), new CreateOptions { Format = "zip", Password = "Abc 1\"&%" }));
            l = Open(zip);
            A.True(l.AnyEncrypted && !l.HeadersEncrypted);
            A.True(l.Entries.Any(e => e.Method.Contains("AES-256")));
            A.True(Engine.RightPassword(l, "Abc 1\"&%") && !Engine.RightPassword(l, "Abc 1"));
            o = New("pzip");
            A.Good(Engine.Extract(l, o, null, Overwrite.Replace, "Abc 1\"&%"));
            Same(src, o);
        }

        [Test] static void Rar()
        {
            var l = Open(Sample("rar5-subdirs.rar"));
            A.Eq("rar5", l.Type); A.True(!l.CanChange);
            var t = Node.Build(l);
            A.Eq(4, t.Count); A.True(t.Find("sub/empty") != null);
            var o = New("rar");
            A.Good(Engine.Extract(l, o, null, Overwrite.Replace, null));
            A.True(File.Exists(Path.Combine(o, "sub", "with space", "long fn.txt")));
            A.Eq("rar", Open(Sample("rar3-subdirs.rar")).Type);
            A.Good(Engine.Test(Open(Sample("rar5-solid.rar")), null));

            l = Open(Sample("rar5-psw.rar"));
            A.True(l.AnyEncrypted && !l.HeadersEncrypted); A.True(l.Comment.Contains("nohdr-password"), l.Comment);
            A.True(Engine.RightPassword(l, "password") && !Engine.RightPassword(l, "x"));
            A.True(Engine.List(Sample("rar5-hpsw.rar"), null, out _).NeedPassword);
            l = Open(Sample("rar5-hpsw.rar"), "password");
            A.True(l.HeadersEncrypted && l.Files > 0);
        }

        [Test] static void RarVolumes()
        {
            var any = Sample("rar3-vols.part2.rar");
            A.Eq(Sample("rar3-vols.part1.rar"), Formats.FirstVolume(any));
            var l = Open(Formats.FirstVolume(any));
            A.True(l.Volumes >= 3, "volumes " + l.Volumes); A.Eq(1, l.Files - l.Entries.Count(e => e.Path.EndsWith("smallfile.txt")));
            A.Good(Engine.Extract(l, New("vol"), null, Overwrite.Replace, null));
            // without the second one
            var d = New("vol2");
            File.Copy(Sample("rar3-vols.part1.rar"), Path.Combine(d, "v.part1.rar"));
            Engine.List(Path.Combine(d, "v.part1.rar"), null, out l);
            var r = Engine.Extract(l, New("vol3"), null, Overwrite.Replace, null);
            A.True(!r.Ok); A.True(r.Reason == Loc.T("err.volume") || r.Reason == Loc.T("err.end"), r.Reason + " / " + string.Join("|", r.Errors));
        }

        [Test] static void Volumes7z()
        {
            var src = Tree("vsrc");
            var arc = Path.Combine(New("v"), "v.7z");
            A.Good(Engine.Create(arc, Top(src), new CreateOptions { Volume = 70000 }));
            A.True(File.Exists(arc + ".003") && !File.Exists(arc));
            A.Eq(arc + ".001", Formats.FirstVolume(arc + ".002"));
            var l = Open(arc + ".001");
            A.Eq("7z", l.Type); A.True(l.Volumes >= 3); A.True(!l.CanChange);
            var o = New("vout");
            A.Good(Engine.Extract(l, o, null, Overwrite.Replace, null));
            Same(src, o);
            File.Delete(arc + ".002");
            A.True(!Engine.List(arc + ".001", null, out _).Ok);
        }

        [Test] static void PackedTar()
        {
            var src = Tree("tsrc");
            var d = New("t");
            var tar = Path.Combine(d, "b.tar");
            A.Good(Engine.Create(tar, Top(src), new CreateOptions { Format = "tar" }));
            var gz = Path.Combine(d, "b.tar.gz");
            A.Good(Engine.Create(gz, new[] { tar }, new CreateOptions { Format = "gzip" }));
            var l = Open(gz);
            A.True(l.PackedTar); A.Eq("TAR.GZ", l.TypeTitle); A.Eq(3, l.Files); A.True(l.PhysicalSize > 0 && l.PhysicalSize < 400000, "size " + l.PhysicalSize);
            int steps = 0;
            var o = New("tout");
            A.Good(Engine.Extract(l, o, null, Overwrite.Replace, null, progress: _ => steps++));
            Same(src, o);
            o = New("tpart");
            A.Good(Engine.Extract(l, o, Node.Build(l).Find("папка с пробелом/вложенная")!.Names(), Overwrite.Replace, null));
            A.Eq(1, Directory.GetFiles(o, "*", SearchOption.AllDirectories).Length);
            A.Good(Engine.Test(l, null));
            // cut in the middle
            var bytes = File.ReadAllBytes(gz);
            File.WriteAllBytes(gz, bytes.Take(bytes.Length / 2).ToArray());
            var r = Engine.Extract(l, New("tbad"), null, Overwrite.Replace, null);
            A.True(!r.Usable, "a damaged one is not good"); A.True(r.Errors.Count > 0);
            // names as "tar czf x.tar.gz ." writes them
            if (!Windows)
            {
                var dot = Path.Combine(d, "dot.tgz");
                System.Diagnostics.Process.Start("tar", new[] { "czf", dot, "-C", src, "." }).WaitForExit();
                l = Open(dot);
                var t = Node.Build(l);
                A.Eq(3, t.Count); A.True(t.Odd); A.Eq(1, t.Files.Count);
                o = New("dot");
                A.Good(Engine.Extract(l, o, t.Find("папка с пробелом")!.Names(), Overwrite.Replace, null));
                A.Eq(2, Directory.GetFiles(o, "*", SearchOption.AllDirectories).Length);
            }
        }

        [Test] static void OverwriteModes()
        {
            var src = New("ow"); File.WriteAllText(Path.Combine(src, "a.txt"), "new");
            var arc = Path.Combine(New("owa"), "a.zip");
            A.Good(Engine.Create(arc, Top(src), new CreateOptions { Format = "zip" }));
            var l = Open(arc);
            var o = New("owo"); var f = Path.Combine(o, "a.txt");
            File.WriteAllText(f, "old");
            A.Good(Engine.Extract(l, o, null, Overwrite.Skip, null)); A.Eq("old", File.ReadAllText(f));
            A.Good(Engine.Extract(l, o, null, Overwrite.Rename, null)); A.Eq("old", File.ReadAllText(f)); A.Eq(2, Directory.GetFiles(o).Length);
            A.Good(Engine.Extract(l, o, null, Overwrite.Replace, null)); A.Eq("new", File.ReadAllText(f));
        }

        [Test] static void NothingLeavesTheFolder()
        {
            var d = New("evil");
            var zip = Path.Combine(d, "evil.zip");
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
                foreach (var n in new[] { "../out1.txt", "a/../../out2.txt", "/abs.txt", "good.txt" })
                    using (var w = new StreamWriter(z.CreateEntry(n).Open())) w.Write(n);
            Engine.List(zip, null, out var l);
            A.True(l.Entries.All(e => !e.Path.Contains("..") && !e.Path.StartsWith("/")));
            var o = Path.Combine(d, "in"); Directory.CreateDirectory(o);
            Engine.Extract(l, o, null, Overwrite.Replace, null);
            A.Eq("evil.zip|in", string.Join("|", Directory.GetFileSystemEntries(d).Select(Path.GetFileName).OrderBy(x => x)));
            A.True(File.Exists(Path.Combine(o, "good.txt")));
            // a link that leads out, and a file through it
            File.Copy(Sample("rar5-evil-symlink-traversal.rar"), Path.Combine(d, "s.rar"));
            Engine.List(Path.Combine(d, "s.rar"), null, out l);
            o = Path.Combine(d, "in", "deep"); Directory.CreateDirectory(o);
            Engine.Extract(l, o, null, Overwrite.Replace, null);
            foreach (var x in Directory.GetFileSystemEntries(o, "*", SearchOption.AllDirectories))
            {
                var t = new FileInfo(x).LinkTarget;
                A.True(t == null || Path.GetFullPath(Path.Combine(Path.GetDirectoryName(x)!, t)).StartsWith(o), "link " + x + " → " + t);
            }
            A.Eq("deep|good.txt", string.Join("|", Directory.GetFileSystemEntries(Path.Combine(d, "in")).Select(Path.GetFileName).Where(x => x == "deep" || x == "good.txt").OrderBy(x => x)));
        }

        [Test] static void AddAndDelete()
        {
            foreach (var f in new[] { "7z", "zip" })
            {
                var src = Tree("ad" + f);
                var arc = Path.Combine(New("ada" + f), "x." + f);
                var pw = f == "zip" ? "abc" : Pass;
                A.Good(Engine.Create(arc, Top(src), new CreateOptions { Format = f, Password = pw }));
                var l = Open(arc, pw);
                var more = Path.Combine(_tmp, "ещё.txt"); File.WriteAllText(more, "ещё");
                A.Good(Engine.Add(l, new[] { more }, 5, pw), "add " + f);
                l = Open(arc, pw);
                A.Eq(4, l.Files); A.True(l.Entries.Single(e => e.Path == "ещё.txt").Encrypted, "the new one is encrypted too");
                A.Eq(f == "7z", l.HeadersEncrypted, "names stay hidden");
                A.Good(Engine.Delete(l, Node.Build(l).Find("папка с пробелом")!.Names(), pw), "delete " + f);
                l = Open(arc, pw);
                A.Eq("readme.txt|ещё.txt", string.Join("|", l.Entries.Where(e => !e.IsDir).Select(e => e.Path).OrderBy(x => x, StringComparer.Ordinal)));
                A.Eq(f == "7z", l.HeadersEncrypted, "names stay hidden after deleting");
                var o = New("ado"); A.Good(Engine.Extract(l, o, null, Overwrite.Replace, pw)); A.Eq("ещё", File.ReadAllText(Path.Combine(o, "ещё.txt")));
            }
        }

        [Test] static void FromAnOpenFolder()
        {
            var src = Tree("osrc"); var arc = Path.Combine(New("oa"), "o.zip");
            A.Good(Jobs.Create(arc, Top(src), new CreateOptions { Format = "zip" }, out var made)); A.Eq(arc, made);
            var l = Open(arc); var n = Node.Build(l).Find("папка с пробелом")!;
            var o = New("oo");
            var names = n.Folders[0].Names().ToList();
            A.Good(Jobs.Extract(l, n.Path, names, o, Overwrite.Replace, null));
            A.Eq("вложенная", string.Join("|", Directory.GetFileSystemEntries(o).Select(Path.GetFileName)));
            A.Eq(1, Jobs.Conflicts(l, n.Path, new[] { n.Folders[0].Path }, o)); A.Eq(0, Jobs.Conflicts(l, "", null, o)); A.Eq(1, Jobs.Conflicts(l, n.Path, null, o));
            File.WriteAllText(Path.Combine(o, "вложенная", "-r.bin"), "mine");
            A.Good(Jobs.Extract(l, n.Path, names, o, Overwrite.Skip, null)); A.Eq("mine", File.ReadAllText(Path.Combine(o, "вложенная", "-r.bin")));
            A.Good(Jobs.Extract(l, n.Path, names, o, Overwrite.Rename, null)); A.True(File.Exists(Path.Combine(o, "вложенная", "-r (2).bin"))); A.Eq("mine", File.ReadAllText(Path.Combine(o, "вложенная", "-r.bin")));
            A.Good(Jobs.Extract(l, n.Path, names, o, Overwrite.Replace, null)); A.Eq(200000L, new FileInfo(Path.Combine(o, "вложенная", "-r.bin")).Length);
            A.Eq(1, Directory.GetFileSystemEntries(o).Length, "no staging left");
            // into an open folder
            var add = Tree("osrc2");
            A.Good(Jobs.Add(l, "папка с пробелом/новая", new[] { Path.Combine(add, "readme.txt"), Path.Combine(add, "папка с пробелом") }, 5, null));
            var t = Node.Build(Open(arc));
            A.True(t.Find("папка с пробелом/новая/папка с пробелом/вложенная") != null); A.Eq(1, t.Find("папка с пробелом/новая")!.Files.Count); A.Eq(3 + 3, t.Count);
            A.Eq(1, Directory.GetFileSystemEntries(Path.Combine(_tmp, "oa")).Length);
            A.True(File.Exists(Path.Combine(add, "readme.txt")), "the files of the user stay");
        }

        [Test] static void NewVolumesInPlaceOfOld()
        {
            var src = Tree("nv"); var arc = Path.Combine(New("nva"), "n.zip");
            A.Good(Jobs.Create(arc, Top(src), new CreateOptions { Format = "zip", Volume = 70000 }, out var made)); A.Eq(arc + ".001", made); A.True(Jobs.Exists(arc)); A.True(Jobs.VolumesOf(arc).Count >= 3);
            File.WriteAllText(arc + ".txt", "x");
            A.Good(Jobs.Create(arc, Top(src), new CreateOptions { Format = "zip" }, out made)); A.Eq(arc, made);
            A.Eq("n.zip|n.zip.txt", string.Join("|", Directory.GetFileSystemEntries(Path.GetDirectoryName(arc)!).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal)));
        }

        [Test] static void SmartFolder()
        {
            var d = New("smart");
            string[] one = { "Игра/readme.txt", "Игра/data/a.bin" };
            Node tree(params string[] files) { var l = new Listing(); foreach (var f in files) l.Entries.Add(new Entry { Raw = f, Path = f }); return Node.Build(l); }
            string at(Node n, string own, bool smart = true) { var p = Jobs.Place(n, d, own, smart); return p.to.Substring(d.Length) + ">" + p.show.Substring(d.Length); }
            var s = Path.DirectorySeparatorChar;
            A.Eq($">{s}Игра", at(tree(one), "Игра"), "no second folder"); A.Eq($">{s}Игра", at(tree(one), "game-v1"));
            A.Eq($"{s}Игра>{s}Игра", at(tree(one), "Игра", false), "switched off");
            A.Eq($"{s}x>{s}x", at(tree("Игра/a", "b.txt"), "x"), "a file beside it"); A.Eq($"{s}x>{s}x", at(tree("a/1", "b/1"), "x")); A.Eq($"{s}x>{s}x", at(tree("one.txt"), "x"), "a file alone keeps its folder");
            Directory.CreateDirectory(Path.Combine(d, "Игра"));
            A.Eq($"{s}game-v1>{s}game-v1", at(tree(one), "game-v1"), "a strange folder of this name is not mixed up"); A.Eq($">{s}Игра", at(tree(one), "Игра"), "its own one is");
        }

        [Test] static void Renaming()
        {
            foreach (var f in new[] { "7z", "zip" })
            {
                var src = Tree("rn" + f); var arc = Path.Combine(New("rna" + f), "x." + f); var pw = f == "zip" ? "abc" : Pass;
                A.Good(Jobs.Create(arc, Top(src), new CreateOptions { Format = f, Password = pw }, out _));
                var l = Open(arc, pw);
                A.Good(Engine.Rename(l, "папка с пробелом", "новое имя 😀", pw)); A.Good(Engine.Rename(l, "readme.txt", "-@чит.txt", pw));
                A.Good(Jobs.NewFolder(Open(arc, pw), "новое имя 😀", "внутри", pw));
                l = Open(arc, pw); var t = Node.Build(l);
                A.Eq(3, l.Files); A.True(t.Find("папка с пробелом") == null); A.True(t.Find("новое имя 😀/внутри") != null); A.Eq(1, t.Find("новое имя 😀/вложенная")!.Count); A.Eq("-@чит.txt", t.Files[0].Path);
                A.Eq(f == "7z", l.HeadersEncrypted, "names stay hidden");
                var o = New("rno"); A.Good(Engine.Extract(l, o, null, Overwrite.Replace, pw)); A.Eq("привет\n", File.ReadAllText(Path.Combine(o, "-@чит.txt")));
            }
        }

        [Test] static void Converting()
        {
            var d = New("conv");
            var l = Open(Sample("rar5-psw.rar"));
            A.Good(Jobs.Convert(l, "password", 0, Path.Combine(d, "a.7z"), new CreateOptions { Password = "новый", HideNames = true }, out var made));
            A.Eq(l.Files, Open(made, "новый").Files);
            l = Open(Sample("rar5-subdirs.rar"));
            A.Good(Jobs.Convert(l, null, 0, Path.Combine(d, "b.zip"), new CreateOptions { Format = "zip" }, out made));
            A.Eq("sub/dir1/file1.txt|sub/dir2/file2.txt|sub/with space/long fn.txt|sub/üȵĩöḋè/file.txt", string.Join("|", Open(made).Entries.Where(e => !e.IsDir).Select(e => e.Path).OrderBy(x => x, StringComparer.Ordinal)));
            // a wrong password, a damaged one: nothing comes out
            var r = Jobs.Convert(Open(Sample("rar5-psw.rar")), "x", 0, Path.Combine(d, "c.zip"), new CreateOptions { Format = "zip" }, out _);
            A.True(!r.Usable && r.WrongPassword);
            A.Eq("a.7z|b.zip", string.Join("|", Directory.GetFileSystemEntries(d).Select(Path.GetFileName).OrderBy(x => x)));
        }

        [Test] static void SelfExtracting()
        {
            var src = Tree("sfx"); var exe = Path.Combine(New("sfxa"), "мой.exe");
            A.Good(Jobs.Create(exe, Top(src), new CreateOptions { Format = "exe", Password = "п", HideNames = true, Volume = 1 << 20 }, out var made)); A.Eq(exe, made);
            var b = File.ReadAllBytes(exe); A.True(b[0] == 'M' && b[1] == 'Z'); A.True(File.ReadAllBytes(Engine.Sfx).SequenceEqual(b.Take((int)new FileInfo(Engine.Sfx).Length)), "the module of 7-Zip is unchanged");
            var l = Open(exe, "п"); A.Eq(3, l.Files); A.True(!l.CanChange); A.True(l.HeadersEncrypted);
            var o = New("sfxo"); A.Good(Engine.Extract(l, o, null, Overwrite.Replace, "п")); Same(src, o);
        }

        [Test] static void Sums()
        {
            var c = new Checksums(); var b = Encoding.ASCII.GetBytes("123456789"); c.Write(b, 0, b.Length);
            A.Eq("CBF43926", c.Crc32); A.Eq("15e2b0d3c33891ebb0f1ef609ec419420c20e320ce94c65fbc8c3312448eb225", c.Sha256);
            A.True(Checksums.Match("SHA-256: 15E2B0D3C33891EBB0F1EF609EC419420C20E320CE94C65FBC8C3312448EB225", c.Crc32, c.Sha256)); A.True(Checksums.Match("cbf43926", c.Crc32, c.Sha256)); A.True(!Checksums.Match("cbf43927 x", c.Crc32, c.Sha256)); A.True(!Checksums.Match("", c.Crc32, c.Sha256));
            // out of archives: the same as the archive itself says
            var src = Tree("sum"); var arc = Path.Combine(New("suma"), "s.7z"); A.Good(Engine.Create(arc, Top(src), new CreateOptions { Password = Pass }));
            var l = Open(arc, Pass);
            foreach (var e in l.Entries.Where(e => !e.IsDir)) { c = new Checksums(); A.Good(Engine.Read(l, e.Raw, c, Pass)); A.Eq(e.Size, c.Length); A.Eq(e.Crc, c.Crc32, e.Path); }
            var f = Path.Combine(src, "readme.txt"); c = new Checksums(); A.Good(Engine.Read(l, "readme.txt", c, Pass)); A.Eq(Checksums.OfFile(f).Sha256, c.Sha256);
            // tar.gz
            var tar = Path.Combine(_tmp, "suma", "s.tar"); A.Good(Engine.Create(tar, Top(src), new CreateOptions { Format = "tar" })); A.Good(Engine.Create(tar + ".gz", new[] { tar }, new CreateOptions { Format = "gzip" }));
            var ms = new MemoryStream(); A.Good(Engine.Read(Open(tar + ".gz"), "readme.txt", ms, null)); A.Eq("привет\n", Encoding.UTF8.GetString(ms.ToArray()));
        }

        [Test] static void Texts1251AndArt()
        {
            A.Eq("привет", TextGuess.Read(Encoding.UTF8.GetBytes("привет"), "a.txt")); A.Eq("привет", TextGuess.Read(Encoding.GetEncoding(1251).GetBytes("привет"), "a.txt"));
            A.Eq("▄█▀ a", TextGuess.Read(Encoding.GetEncoding(437).GetBytes("▄█▀ a"), "x.nfo")); A.Eq("приве", TextGuess.Read(Encoding.UTF8.GetBytes("привет").Take(11).ToArray(), "a.txt"), "cut in a letter");
            A.Eq(null, TextGuess.Read(new byte[] { 1, 0, 2 }, "a.txt")); A.Eq("ab", TextGuess.Read(new byte[] { 0xff, 0xfe, 97, 0, 98, 0 }, "a")); A.Eq("", TextGuess.Read(new byte[0], "a"));
        }

        [Test] static void ProfilesAndNames()
        {
            var p = new Profile { Name = "Бэкап трекера", Format = "zip", Level = 9, Volume = "700m", Each = true, Date = true, Secret = "abc" };
            var q = Profile.FromJson(Profile.ToJson(new[] { p, new Profile { Name = "2" } }));
            A.Eq(2, q.Count); A.Eq(p.Id, q[0].Id); A.Eq("Бэкап трекера", q[0].Name); A.Eq(9, q[0].Level); A.True(q[0].Each && q[0].Date); A.Eq("abc", q[0].Secret); A.Eq("7z", q[1].Format);
            A.Eq(0, Profile.FromJson("{\"profiles\":[{\"Id\":\"\\\" & calc\"},{\"Name\":\"x\"},5]}").Count);
            Profile.Save(q); A.Eq(2, Profile.Load().Count);
            A.Eq("Бэкап 2026-01-05", Profile.Dated("Бэкап", new DateTime(2026, 1, 5)));
            var d = New("nf"); Directory.CreateDirectory(Path.Combine(d, "v1.2")); foreach (var f in new[] { "a.txt", "a.jpg", "b.txt", ".conf" }) File.WriteAllText(Path.Combine(d, f), "");
            A.Eq("v1.2|a.txt|a.jpg|b|.conf", string.Join("|", Jobs.NamesFor(new[] { "v1.2", "a.txt", "a.jpg", "b.txt", ".conf" }.Select(x => Path.Combine(d, x)))));
        }

        [Test] static void NotAnArchive()
        {
            var f = Path.Combine(New("bad"), "x.rar"); File.WriteAllText(f, "this is no archive");
            var r = Engine.List(f, null, out var l);
            A.True(!r.Usable); A.Eq(Loc.T("err.notArchive"), r.Reason, string.Join("|", r.Errors)); A.True(!r.NeedPassword);
            r = Engine.List(Path.Combine(_tmp, "none.zip"), null, out l);
            A.True(!r.Usable); A.Eq(Loc.T("err.gone"), r.Reason, string.Join("|", r.Errors));
        }

        [Test] static void DamagedData()
        {
            var src = Tree("dsrc");
            var arc = Path.Combine(New("d"), "d.7z");
            A.Good(Engine.Create(arc, Top(src), new CreateOptions()));
            var b = File.ReadAllBytes(arc);
            for (int i = 0; i < 50; i++) b[b.Length / 2 + i] ^= 0x55;
            File.WriteAllBytes(arc, b);
            var r = Engine.Test(Open(arc), null);
            A.True(!r.Usable); A.True(!r.WrongPassword); A.Eq(Loc.T("err.data"), r.Reason);
        }

        [Test] static void ProgressPauseCancel()
        {
            var src = New("big");
            var b = new byte[60_000_000]; new Random(3).NextBytes(b);
            File.WriteAllBytes(Path.Combine(src, "b.bin"), b);
            var arc = Path.Combine(New("biga"), "b.7z");
            var seen = new List<Step>();
            var c = new JobControl();
            bool stopped = false;
            var r = Engine.Create(arc, Top(src), new CreateOptions { Level = 1 }, s =>
            {
                lock (seen) seen.Add(s);
                if (s.Percent > 10 && !stopped) { stopped = true; c.Pause(true); new Timer(_ => c.Pause(false), null, 600, -1); }
            }, c);
            A.Good(r); A.True(seen.Count > 3, string.Join(";", seen.Select(s => s.Percent + s.File))); A.Eq(60_000_000L, seen.Last().Total); A.True(seen.Any(s => s.File.EndsWith("b.bin")), "file name"); A.True(seen.Last().Percent > 60, "last " + seen.Last().Percent);
            c = new JobControl();
            File.WriteAllText(Path.Combine(_tmp, "biga", "c.7z"), "the old one");
            r = Jobs.Create(Path.Combine(_tmp, "biga", "c.7z"), Top(src), new CreateOptions { Level = 9 }, out _, s => c.Cancel(), c);
            A.True(r.Cancelled && !r.Ok, "cancelled " + r.Code);
            A.Eq("the old one", File.ReadAllText(Path.Combine(_tmp, "biga", "c.7z")), "a stopped job does not touch it"); A.Eq(2, Directory.GetFileSystemEntries(Path.Combine(_tmp, "biga")).Length, "nothing is left");
            // a stopped unpacking leaves no half of a file
            c = new JobControl();
            var bo = New("bigo");
            r = Jobs.Extract(Open(arc), "", null, bo, Overwrite.Replace, null, progress: s => { if (s.Percent > 0) c.Cancel(); }, ctl: c);
            if (r.Cancelled) A.True(!File.Exists(Path.Combine(bo, "b.bin")) || new FileInfo(Path.Combine(bo, "b.bin")).Length == b.Length, "half a file");
        }

        [Test] static void WebMark()
        {
            if (!Windows) return;
            var src = Tree("ws"); var arc = Path.Combine(New("w"), "w.zip");
            A.Good(Engine.Create(arc, Top(src), new CreateOptions { Format = "zip" }));
            File.WriteAllText(arc + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            var o = New("wo"); A.Good(Engine.Extract(Open(arc), o, null, Overwrite.Replace, null, webMark: true));
            A.True(File.ReadAllText(Path.Combine(o, "readme.txt:Zone.Identifier")).Contains("ZoneId=3"));
            o = New("wo2"); A.Good(Engine.Extract(Open(arc), o, null, Overwrite.Replace, null));
            A.True(!File.Exists(Path.Combine(o, "readme.txt:Zone.Identifier")));
        }

        [Test] static void OldZipNames()
        {
            if (!Windows) return;       // the 7z of Linux knows no code pages
            // a ZIP of the old days: names in cp866 without a word about it
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var zip = Path.Combine(New("cp"), "old.zip");
            using (var z = new ZipArchive(File.Create(zip), ZipArchiveMode.Create, false, Encoding.GetEncoding(866)))
                using (var w = new StreamWriter(z.CreateEntry("Привет.txt").Open())) w.Write("x");
            // .NET marks other names as UTF-8 only when it writes UTF-8
            A.Good(Engine.List(zip, null, out var l, 866));
            A.Eq("Привет.txt", l.Entries[0].Path);
            var o = New("cpo"); A.Good(Engine.Extract(l, o, new[] { l.Entries[0].Raw }, Overwrite.Replace, null, 866));
            A.True(File.Exists(Path.Combine(o, "Привет.txt")));
        }

        // ------------------------------------------------------------------ without the engine

        [Test] static void FormatNames()
        {
            A.Eq("Pack", Formats.BaseName("/x/Pack.part01.rar")); A.Eq("a", Formats.BaseName("a.tar.gz")); A.Eq("a", Formats.BaseName("a.tgz")); A.Eq("a.b", Formats.BaseName("a.b.7z.001"));
            A.Eq("v1.2", Formats.BaseName("v1.2.zip")); A.Eq("noext_", Formats.BaseName("noext")); A.Eq("x", Formats.BaseName("x .zip")); A.Eq("backup", Formats.BaseName("backup.zip"));
            bool all(string _) => true;
            A.Eq("x.part01.rar", Formats.FirstVolume("x.part07.rar", all)); A.Eq("x.rar", Formats.FirstVolume("x.r05", all)); A.Eq("x.zip", Formats.FirstVolume("x.z02", all)); A.Eq("x.7z.001", Formats.FirstVolume("x.7z.014", all));
            A.Eq("x.part07.rar", Formats.FirstVolume("x.part07.rar", _ => false)); A.Eq("x.rar", Formats.FirstVolume("x.rar", all));
            A.True(Formats.IsArchiveName("a.RAR") && Formats.IsArchiveName("a.r00") && !Formats.IsArchiveName("a.docx") && Formats.CanTry("a.docx") && !Formats.CanTry("a.txt"));
            A.True(Formats.CanRun("x.EXE") && Formats.CanRun("x.exe. ") && Formats.CanRun("a.txt.lnk") && !Formats.CanRun("x.txt") && !Formats.CanRun("x.png"));
            A.Eq("audio", Formats.Kind("a.FLAC")); A.Eq("Аудио FLAC", Formats.KindTitle("a.flac")); A.Eq("Файл", Formats.KindTitle("noext")); A.Eq("archive", Formats.Kind("x.7z"));
        }

        [Test] static void Sizes()
        {
            A.Eq(0L, Formats.VolumeBytes("")); A.Eq(100L << 20, Formats.VolumeBytes("100")); A.Eq(4L << 30, Formats.VolumeBytes("4 ГБ")); A.Eq((long)(1.5 * (1 << 30)), Formats.VolumeBytes("1,5g")); A.Eq(700L << 20, Formats.VolumeBytes("700 MB"));
            A.Eq(null, Formats.VolumeBytes("abc")); A.Eq(null, Formats.VolumeBytes("10 б")); A.Eq(null, Formats.VolumeBytes("-5m"));
            A.Eq("1,24 ГБ", Formats.Size(1331439862)); A.Eq("38,4 МБ", Formats.Size(40265318)); A.Eq("512 Б", Formats.Size(512)); A.Eq("1 КБ", Formats.Size(1024)); A.Eq("", Formats.Size(-1)); A.Eq("1 МБ", Formats.Size((1 << 20) - 10));
            A.Eq("2 секунды", Formats.Time(1.2)); A.Eq("5 минут", Formats.Time(300)); A.Eq("1 час 30 минут", Formats.Time(5400));
        }

        [Test] static void Steps()
        {
            A.Eq(45, Engine.ParseStep(" 45% 12 - папка/файл 1.txt   ")!.Percent); A.Eq("папка/файл 1.txt", Engine.ParseStep(" 45% 12 - папка/файл 1.txt   ")!.File);
            A.Eq("a.txt", Engine.ParseStep("  7% + a.txt")!.File); A.Eq("", Engine.ParseStep("  0%")!.File); A.Eq(null, Engine.ParseStep("100% sure"));
            var m = new Meter { Total = 1000_000_000 };
            for (int i = 0; i <= 50; i++) m.Set(i, i * 0.1);
            A.Eq(100, (int)Math.Round(m.Speed / 1e6)); A.Eq(5, (int)Math.Round(m.Left));
            m.Pause(true, 5.0); m.Pause(false, 100.0); m.Set(51, 100.1);
            A.Eq(100, (int)Math.Round(m.Speed / 1e6), "a pause does not count");
        }

        [Test] static void SettingsFile()
        {
            var s = new Settings { Format = "zip", Level = 9, Volume = "700m", Theme = "dark" };
            s.Recent.Add("D:\\ё.rar");
            var t = Settings.FromJson(s.ToJson());
            A.Eq("zip", t.Format); A.Eq(9, t.Level); A.Eq("700m", t.Volume); A.Eq("D:\\ё.rar", t.Recent[0]);
            t = Settings.FromJson("{\"Format\":\"bad\",\"Level\":3,\"Volume\":\"zz\",\"W\":\"x\"}");
            A.Eq("7z", t.Format); A.Eq(5, t.Level); A.Eq("", t.Volume); A.Eq(1180, t.W);
            // two windows
            var a = new Settings(); var b = new Settings();
            a.Change(x => Settings.Push(x.Recent, "1", 5)); b.Change(x => Settings.Push(x.Recent, "2", 5));
            A.Eq("2|1", string.Join("|", Settings.Load().Recent));
        }

        [Test] static void Update()
        {
            const string j = "{\"tag_name\":\"1.0.1\",\"html_url\":\"p\",\"assets\":[{\"name\":\"ArtCoreArchive-portable.zip\"},{\"name\":\"ArtCoreArchive-Setup-1.0.1.exe\",\"browser_download_url\":\"u\",\"size\":5}]}";
            A.Eq("u", Updates.FromReleaseJson(j, "1.0.0")!.Url); A.Eq(null, Updates.FromReleaseJson(j, "1.0.1"));
        }

        [Test] static void VersionsAgree()
        {
            var v = AppInfo.Version;
            A.True(File.ReadAllText(Path.Combine(Root, "src/Archive/ArtCoreArchive.csproj")).Contains("<Version>" + v + "</Version>"), "csproj");
            A.True(File.ReadAllText(Path.Combine(Root, "src/Archive/ArtCoreArchive.csproj")).Contains("<FileVersion>" + v + ".0</FileVersion>"), "csproj file");
            A.True(File.ReadAllText(Path.Combine(Root, "setup.iss")).Contains("#define AppVersion   \"" + v + "\""), "setup.iss");
        }

        [Test] static void Texts()
        {
            var code = string.Join("\n", Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories).Where(f => !f.EndsWith("Strings.cs") && !f.Contains("obj")).Select(File.ReadAllText));
            var have = new HashSet<string>(Loc.All().Select(x => x.Key));
            var missing = Regex.Matches(code, @"Loc\.(?:T|Plural)\(""([\w.]+)""[,)]").Select(m => m.Groups[1].Value).Where(k => !have.Contains(k)).Distinct().ToList();
            A.Eq("", string.Join(", ", missing), "texts that are missing");
            var dead = have.Where(k => !code.Contains("\"" + k + "\"") && !Regex.IsMatch(k, @"^(size|kind|json|level|levelHint|cp|col|vol)\.")).ToList();
            A.Eq("", string.Join(", ", dead), "texts that nobody shows");
            foreach (var x in Loc.All())
            {
                string args(string s) => string.Join("", Regex.Matches(s, @"\{\d").Select(m => m.Value).Distinct().OrderBy(c => c));
                A.Eq(args(x.Value[0]), args(x.Value[1]), x.Key);
            }
        }
    }
}
