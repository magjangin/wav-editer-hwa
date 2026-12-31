using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using PowerRenameAvalonia.Mcp;
using PowerRenameAvalonia.Models;
using PowerRenameAvalonia.Services;
using PowerRenameAvalonia.ViewModels;

namespace PowerRenameAvalonia.Tests;

/// <summary>
/// <c>dotnet run -- --test</c> 로 실행하는 무결성 자체 테스트 (별도 테스트 프로젝트 없이 배포본에서도 실행 가능).
/// </summary>
public static class SelfTests
{
    private static int _passed;

    public static int Run()
    {
        Console.WriteLine("=== RenameEngine ===");
        TestEngine();

        Console.WriteLine("\n=== FileRenamer ===");
        WithTempDir(TestCaseOnlyRename);
        WithTempDir(TestBatchChainAndSwapRename);

        Console.WriteLine("\n=== BmsSyncService ===");
        WithTempDir(TestBmsSyncRelativeAndName);
        WithTempDir(TestBmsPreservesBomAndLineEndings);
        WithTempDir(TestBmsNoChangeNoBackup);
        WithTempDir(TestBmsPrefixDirectoryIsNotParent);
        WithTempDir(TestBmsSameFileNameInDifferentSceneFolders);
        WithTempDir(TestBmsFolderRenameUpdatesRelativePaths);
        WithTempDir(TestDecomposedNames);

        Console.WriteLine("\n=== MainViewModel (GUI 흐름) ===");
        WithTempDir(TestGuiApplySyncsBmsAndUndoRestores);
        WithTempDir(TestDeselectClearsConflict);
        WithTempDir(TestConflictWithUnmodifiedItem);
        WithTempDir(TestFilterFollowsNewNames);
        WithTempDir(TestSelectAllAfterPartialDeselect);
        WithTempDir(TestInclusionTogglesLiveSync);
        WithTempDir(TestRemoveNonWavAndClearAll);
        WithTempDir(TestApplyRightAfterTypingUsesLatestText);
        WithTempDir(TestExcludedItemsAreUnselectedBeforeRescan);

        Console.WriteLine("\n=== McpServer & McpTools (E2E) ===");
        WithTempDir(TestMcpEndToEnd);

        Console.WriteLine($"\nAll {_passed} tests passed successfully!");
        return 0;
    }

    private static void TestEngine()
    {
        static string T(string name, RenameOptions o) => RenameEngine.Transform(name, false, o, out _);

        AssertEqual(T("000201_하트 지상_dt1.48.wav", new("_dt", "_tempo")),
            "000201_하트 지상_tempo1.48.wav", "Simple replace");
        AssertEqual(T("000201_하트 지상_dt1.48.wav", new(@"_dt(\d+\.\d+)", "_speed$1", UseRegex: true)),
            "000201_하트 지상_speed1.48.wav", "Regex capture group");
        AssertEqual(T("MyAudioFile.WAV", new("Audio", "Sound", Scope: RenameScope.NameOnly, Formatting: TextFormatting.Lowercase)),
            "mysoundfile.WAV", "NameOnly scope + Lowercase formatting");
        AssertEqual(T("sample.wav", new("wav", "ogg", Scope: RenameScope.ExtensionOnly)),
            "sample.ogg", "ExtensionOnly scope");
        AssertEqual(T("abc_abc_abc.wav", new("abc", "xyz", MatchAll: false)),
            "xyz_abc_abc.wav", "Match first occurrence only");
        AssertEqual(T("ABC_abc.wav", new("abc", "x", MatchCase: true)),
            "ABC_x.wav", "Match case");

        var bad = RenameEngine.Create(new RenameOptions("(", "x", UseRegex: true));
        AssertEqual(bad.Transform("a(b.wav", false, out var err), "a(b.wav", "Invalid regex keeps original name");
        AssertTrue(err?.StartsWith("정규식 오류") == true, "Invalid regex reports error");

        // 폴더는 Scope와 무관하게 이름 전체가 대상
        AssertEqual(RenameEngine.Transform("scene.v2", true, new RenameOptions("v2", "v3", Scope: RenameScope.NameOnly), out _),
            "scene.v3", "Directory ignores extension scope");

        // 로캘 무관(터키어 İ 문제 방지) + Windows 예약 이름·끝 점/공백 거부
        var prevCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            AssertEqual(T("TITLE.wav", new("zzz", "q", Scope: RenameScope.NameOnly, Formatting: TextFormatting.Lowercase)),
                "title.wav", "Lowercase is culture-invariant (tr-TR)");
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = prevCulture; }

        RenameEngine.Transform("a.wav", false, new RenameOptions("a", "con"), out var errReserved);
        AssertTrue(errReserved != null, "Reserved device name (con.wav) is rejected");
        RenameEngine.Transform("a.wav", false, new RenameOptions("a", "CON "), out var errReservedSpace);
        AssertTrue(errReservedSpace != null, "Reserved device name with trailing space before dot (CON .wav) is rejected");
        RenameEngine.Transform("a.wav", false, new RenameOptions("a.wav", "nul.txt"), out var errReservedExt);
        AssertTrue(errReservedExt != null, "Reserved device name with custom extension (nul.txt) is rejected");
        RenameEngine.Transform("a.wav", false, new RenameOptions("a", "CONIN$"), out var errConIn);
        AssertTrue(errConIn != null, "Reserved device name (CONIN$.wav) is rejected");
        RenameEngine.Transform("a.wav", false, new RenameOptions("a", "conout$"), out var errConOut);
        AssertTrue(errConOut != null, "Reserved device name (conout$.wav) is rejected");
        RenameEngine.Transform("a.wav", false, new RenameOptions("a.wav", "a.wav."), out var errDot);
        AssertTrue(errDot != null, "Trailing dot is rejected");
        RenameEngine.Transform("a b.wav", false, new RenameOptions("b.wav", " "), out var errSpace);
        AssertTrue(errSpace != null, "Trailing space is rejected");

        // 사용할 수 없는 파일명 문자 및 빈 이름 거부
        foreach (var badChar in new[] { "/", ":", "*" })
        {
            AssertEqual(RenameEngine.Transform("kick.wav", false, new RenameOptions("kick", $"bad{badChar}name"), out var charErr),
                "kick.wav", $"Invalid filename char '{badChar}' keeps original");
            AssertTrue(!string.IsNullOrEmpty(charErr), $"Invalid filename char '{badChar}' reports error");
        }
        AssertEqual(RenameEngine.Transform("kick.wav", false, new RenameOptions("kick.wav", "   "), out var emptyErr),
            "kick.wav", "Blank filename keeps original");
        AssertTrue(!string.IsNullOrEmpty(emptyErr), "Blank filename reports error");
    }

    private static void TestCaseOnlyRename(string dir)
    {
        string oldPath = Path.Combine(dir, "kick.wav");
        string newPath = Path.Combine(dir, "KICK.wav");
        File.WriteAllText(oldPath, "x");

        FileRenamer.Move(oldPath, newPath, false);
        AssertEqual(Path.GetFileName(Directory.GetFiles(dir).Single()), "KICK.wav", "Case-only rename (2-pass move)");

        File.WriteAllText(Path.Combine(dir, "snare.wav"), "y");
        AssertThrows<IOException>(() => FileRenamer.Move(newPath, Path.Combine(dir, "snare.wav"), false),
            "Refuses to overwrite existing target");
    }

    private static void TestBatchChainAndSwapRename(string dir)
    {
        string p1 = Path.Combine(dir, "1.wav");
        string p2 = Path.Combine(dir, "2.wav");
        string p3 = Path.Combine(dir, "3.wav");
        File.WriteAllText(p1, "one");
        File.WriteAllText(p2, "two");

        // 연쇄 리네임: 1.wav -> 2.wav, 2.wav -> 3.wav
        var chainResults = FileRenamer.MoveBatch([
            new RenamedPath(p1, p2),
            new RenamedPath(p2, p3)
        ]);
        AssertTrue(chainResults.All(r => r.Error == null), "Batch chain rename has no errors");
        AssertEqual(File.ReadAllText(p2), "one", "Chain moved 1.wav -> 2.wav");
        AssertEqual(File.ReadAllText(p3), "two", "Chain moved 2.wav -> 3.wav");

        // 맞교환 리네임: 2.wav <-> 3.wav
        var swapResults = FileRenamer.MoveBatch([
            new RenamedPath(p2, p3),
            new RenamedPath(p3, p2)
        ]);
        AssertTrue(swapResults.All(r => r.Error == null), "Batch swap rename has no errors");
        AssertEqual(File.ReadAllText(p2), "two", "Swap restored 2.wav content");
        AssertEqual(File.ReadAllText(p3), "one", "Swap restored 3.wav content");
    }

    private static void TestBmsSyncRelativeAndName(string dir)
    {
        string bms = Path.Combine(dir, "hwa2.bms");
        File.WriteAllText(bms,
            "#TITLE test\n#WAV001 10번 씬 wav폴더\\000201_하트 지상_dt1.48.wav\n#WAV002 bgm.wav\n#wav003 other/000201_하트 지상_dt1.48.wav\n",
            new UTF8Encoding(false));

        var renames = new[]
        {
            new RenamedPath(Path.Combine(dir, "10번 씬 wav폴더", "000201_하트 지상_dt1.48.wav"),
                            Path.Combine(dir, "10번 씬 wav폴더", "000201_하트 지상_tempo1.48.wav"))
        };

        int synced = BmsSyncService.SyncBmsFile(bms, renames, out var err);
        AssertEqual(err ?? "", "", "BMS sync has no error");
        AssertEqual(synced.ToString(), "2", "BMS synced relative + filename-matched lines");

        string text = File.ReadAllText(bms);
        AssertTrue(text.Contains("#WAV001 10번 씬 wav폴더\\000201_하트 지상_tempo1.48.wav"), "Relative path line updated");
        AssertTrue(text.Contains("#wav003 other/000201_하트 지상_tempo1.48.wav"), "Filename match keeps original '/' separator");
        AssertTrue(text.Contains("#WAV002 bgm.wav"), "Unrelated line untouched");
        AssertTrue(File.Exists(bms + ".bak"), "Backup created when lines changed");
    }

    // 맥에서 만든 파일 이름은 한글이 자모로 풀려 있다(NFD). 눈에 같은 이름이면 검색과 #WAV 동기화도 되어야 한다.
    private static void TestDecomposedNames(string dir)
    {
        static string Nfd(string s) => s.Normalize(NormalizationForm.FormD);

        AssertEqual(RenameEngine.Transform(Nfd("꺾어 드럼.wav"), false, new("꺾어", "정박"), out _), "정박 드럼.wav", "Decomposed file name matches composed search");
        AssertEqual(RenameEngine.Transform("꺾어 드럼.wav", false, new(Nfd("꺾어"), "정박"), out _), "정박 드럼.wav", "Composed file name matches decomposed search");
        AssertEqual(RenameEngine.Transform(Nfd("ガ1.wav"), false, new(@"^ガ(\d)", "ga$1", UseRegex: true), out _), "ga1.wav", "Regex sees composed name");
        AssertEqual(RenameEngine.Transform(Nfd("꺾어 드럼.wav"), false, new("kick", "snare"), out _), Nfd("꺾어 드럼.wav"), "Unmatched decomposed name stays as on disk");
        AssertEqual(RenameEngine.Transform("a\uD800b.wav", false, new("b", "c"), out _), "a\uD800c.wav", "Broken surrogate name does not throw");

        string sub = Path.Combine(dir, "씬");
        Directory.CreateDirectory(sub);
        File.WriteAllText(Path.Combine(dir, Nfd("꺾어.wav")), "");
        File.WriteAllText(Path.Combine(sub, Nfd("드럼.wav")), "");
        string bms = Path.Combine(dir, "mac.bms");
        File.WriteAllText(bms, "#WAV01 꺾어.wav\n#WAV02 씬\\드럼.wav\n#WAV03 없음.wav\n", new UTF8Encoding(false));

        var scan = JsonNode.Parse(McpTools.Create().Single(tool => tool.Name == "scan_wav_assets")
            .ExecuteAsync(new JsonObject { ["directory"] = dir }, default).GetAwaiter().GetResult().text)!;
        AssertEqual(scan["missing_wav_files_count"]!.ToString(), "3", "Scan reports names the game cannot open");
        AssertEqual(scan["unicode_form_mismatch_count"]!.ToString(), "1", "Scan points out names that differ only in Unicode form");

        int synced = BmsSyncService.SyncBmsFile(bms, new[]
        {
            new RenamedPath(Path.Combine(dir, Nfd("꺾어.wav")), Path.Combine(dir, "정박.wav")),
            new RenamedPath(Path.Combine(sub, Nfd("드럼.wav")), Path.Combine(sub, "북.wav"))
        }, out var err);
        AssertEqual(err ?? "", "", "Decomposed BMS sync has no error");
        AssertEqual(synced.ToString(), "2", "Decomposed names update composed #WAV lines");
        AssertEqual(File.ReadAllText(bms), "#WAV01 정박.wav\n#WAV02 씬\\북.wav\n#WAV03 없음.wav\n", "BMS lines point to the new names");
    }

    private static void TestBmsPreservesBomAndLineEndings(string dir)
    {
        string bms = Path.Combine(dir, "a.bms");
        File.WriteAllText(bms, "#TITLE t\r\n#WAV01\ta_dt1.wav  \r\n#BPM 120\r\n", new UTF8Encoding(true));

        BmsSyncService.SyncBmsFile(bms, [new RenamedPath(Path.Combine(dir, "a_dt1.wav"), Path.Combine(dir, "a_dt2.wav"))], out _);

        byte[] bytes = File.ReadAllBytes(bms);
        AssertTrue(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 BOM preserved");
        AssertEqual(Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), "#TITLE t\r\n#WAV01\ta_dt2.wav\r\n#BPM 120\r\n",
            "CRLF and tab separator preserved");
    }

    private static void TestBmsNoChangeNoBackup(string dir)
    {
        string bms = Path.Combine(dir, "a.bms");
        File.WriteAllText(bms, "#WAV01 keep.wav\n");
        int synced = BmsSyncService.SyncBmsFile(bms, [new RenamedPath(Path.Combine(dir, "x.wav"), Path.Combine(dir, "y.wav"))], out _);
        AssertEqual(synced.ToString(), "0", "No matching lines");
        AssertTrue(!File.Exists(bms + ".bak"), "No backup overwrite when nothing changed");
    }

    private static void TestBmsPrefixDirectoryIsNotParent(string dir)
    {
        // "chart" 폴더의 BMS 기준으로 "chart2\a.wav" 는 하위 경로가 아님 → 상대경로 매핑 금지, 파일명 매칭만
        string chartDir = Path.Combine(dir, "chart");
        Directory.CreateDirectory(chartDir);
        string bms = Path.Combine(chartDir, "a.bms");
        File.WriteAllText(bms, "#WAV01 2\\a.wav\n");

        BmsSyncService.SyncBmsFile(bms, [new RenamedPath(Path.Combine(dir, "chart2", "a.wav"), Path.Combine(dir, "chart2", "b.wav"))], out _);
        AssertEqual(File.ReadAllText(bms), "#WAV01 2\\b.wav\n", "Sibling prefix folder handled by filename match only");

        // 이름이 ".."로 시작하는 실제 하위 폴더(..hidden)는 외부 경로로 오판하면 안 된다.
        string dotHidden = Path.Combine(chartDir, "..hidden");
        Directory.CreateDirectory(dotHidden);
        string otherSub = Path.Combine(chartDir, "other");
        Directory.CreateDirectory(otherSub);
        File.WriteAllBytes(Path.Combine(otherSub, "same.wav"), [1]);
        File.WriteAllBytes(Path.Combine(dotHidden, "same_new.wav"), [2]);
        string dotBms = Path.Combine(chartDir, "dot.bms");
        File.WriteAllText(dotBms, "#WAV01 ..hidden\\same.wav\n#WAV02 other\\same.wav\n");

        int dotSynced = BmsSyncService.SyncBmsFile(dotBms, [new RenamedPath(Path.Combine(dotHidden, "same.wav"), Path.Combine(dotHidden, "same_new.wav"))], out _);
        AssertEqual(dotSynced.ToString(), "1", "Child folder starting with '..' matched by relative path only");
        AssertTrue(File.ReadAllText(dotBms).Contains("#WAV01 ..hidden\\same_new.wav") && File.ReadAllText(dotBms).Contains("#WAV02 other\\same.wav"),
            "Child folder starting with '..' does not affect sibling folder");
    }

    private static void TestBmsSameFileNameInDifferentSceneFolders(string dir)
    {
        string s1 = Path.Combine(dir, "1번 씬");
        string s2 = Path.Combine(dir, "2번 씬");
        Directory.CreateDirectory(s1);
        Directory.CreateDirectory(s2);

        string s1File = Path.Combine(s1, "same.wav");
        string s2Old = Path.Combine(s2, "same.wav");
        string s2New = Path.Combine(s2, "same_renamed.wav");
        File.WriteAllBytes(s1File, [1]);
        File.WriteAllBytes(s2New, [2]); // 2번 씬만 디스크에서 리네임 완료된 상태

        string bms = Path.Combine(dir, "hwa2.bms");
        File.WriteAllText(bms, "#WAV01 1번 씬\\same.wav\n#WAV02 2번 씬\\same.wav\n", new UTF8Encoding(false));

        int synced = BmsSyncService.SyncBmsFile(bms, [new RenamedPath(s2Old, s2New)], out var err);
        AssertEqual(err ?? "", "", "Same-name multi-scene BMS sync has no error");
        AssertEqual(synced.ToString(), "1", "Only renamed scene line updated");

        string after = File.ReadAllText(bms);
        AssertTrue(after.Contains("#WAV01 1번 씬\\same.wav"), "Untouched scene line stays unchanged");
        AssertTrue(after.Contains("#WAV02 2번 씬\\same_renamed.wav"), "Renamed scene line updated");
    }

    private static void TestBmsFolderRenameUpdatesRelativePaths(string dir)
    {
        string oldFolder = Path.Combine(dir, "1번 씬");
        string newFolder = Path.Combine(dir, "1번 씬_v2");
        Directory.CreateDirectory(newFolder);
        File.WriteAllBytes(Path.Combine(newFolder, "a.wav"), [1]);

        string bms = Path.Combine(dir, "hwa2.bms");
        File.WriteAllText(bms, "#WAV01 1번 씬\\a.wav\n#WAV02 1번 씬/b.wav\n", new UTF8Encoding(false));

        int synced = BmsSyncService.SyncBmsFile(bms, [new RenamedPath(oldFolder, newFolder, IsDirectory: true)], out var err);
        AssertEqual(err ?? "", "", "Folder rename BMS sync has no error");
        AssertEqual(synced.ToString(), "2", "Folder rename updates both backslash and slash BMS lines");

        string after = File.ReadAllText(bms);
        AssertTrue(after.Contains("#WAV01 1번 씬_v2\\a.wav"), "Folder rename preserves backslash separator");
        AssertTrue(after.Contains("#WAV02 1번 씬_v2/b.wav"), "Folder rename preserves forward slash separator");

        // 여러 BMS 파일이 있을 때 알파벳순 첫 번째 파일을 일관되게 선택해야 한다.
        File.WriteAllText(Path.Combine(dir, "aaa_first.bms"), "#TITLE a\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "zzz_last.bms"), "#TITLE z\n", new UTF8Encoding(false));
        AssertEqual(BmsSyncService.DetectBmsFile([dir]) ?? "", Path.Combine(dir, "aaa_first.bms"), "DetectBmsFile picks alphabetically first BMS");
        AssertEqual(BmsSyncService.ReadWavDefinitions(bms).Count.ToString(), "2", "ReadWavDefinitions reads both updated lines");
    }

    private static void TestGuiApplySyncsBmsAndUndoRestores(string root)
    {
        string scene = Path.Combine(root, "1번 씬 wav폴더");
        Directory.CreateDirectory(scene);
        File.WriteAllBytes(Path.Combine(scene, "000201_하트_dt1.48.wav"), [1]);
        File.WriteAllBytes(Path.Combine(scene, "000202_하트_dt1.48.wav"), [2]);
        string bms = Path.Combine(root, "hwa2.bms");
        // 난이도별 채보가 효과음을 함께 쓰는 폴더: 이름순으로 뒤에 오는 채보도 함께 맞아야 한다.
        string hard = Path.Combine(root, "hwa3.bms");
        File.WriteAllText(hard, "#WAV0A 1번 씬 wav폴더/000202_하트_dt1.48.wav\r\n", new UTF8Encoding(false));
        byte[] hardBytes = File.ReadAllBytes(hard);
        string original = "#TITLE t\n#WAV01 1번 씬 wav폴더\\000201_하트_dt1.48.wav\n#WAV02 1번 씬 wav폴더\\000202_하트_dt1.48.wav\n";
        File.WriteAllText(bms, original, new UTF8Encoding(true));
        byte[] originalBytes = File.ReadAllBytes(bms);

        var vm = new MainViewModel();
        vm.AddPaths([root]);
        AssertEqual(vm.DetectedBmsPath ?? "", bms, "GUI auto-detects BMS in dropped folder");

        vm.SearchText = "_dt1.48";
        vm.ReplaceText = "_dt1.50";
        AssertEqual(vm.RenamedCount.ToString(), "2", "Preview counts 2 renames");

        vm.ApplyRenameAsync().GetAwaiter().GetResult();
        AssertTrue(File.Exists(Path.Combine(scene, "000201_하트_dt1.50.wav")), "GUI renamed file on disk");
        string after = File.ReadAllText(bms);
        // 회귀 방지: 이전 구현은 적용 직후 OriginalName을 덮어써 BMS 동기화가 0행이었다.
        AssertTrue(after.Contains("000201_하트_dt1.50.wav") && after.Contains("000202_하트_dt1.50.wav"),
            "GUI apply syncs BMS #WAV lines for successful renames");
        AssertTrue(File.ReadAllText(hard).Contains("#WAV0A 1번 씬 wav폴더/000202_하트_dt1.50.wav"), "GUI apply also syncs the other chart in the folder");
        AssertTrue(vm.StatusMessage.Contains("채보 2개, 3개 행"), "GUI status counts both charts");

        vm.UndoRenameAsync().GetAwaiter().GetResult();
        AssertTrue(File.Exists(Path.Combine(scene, "000201_하트_dt1.48.wav")), "Undo restores file name");
        AssertTrue(File.ReadAllBytes(bms).AsSpan().SequenceEqual(originalBytes), "Undo restores BMS bytes exactly (BOM kept)");
        AssertTrue(File.ReadAllBytes(hard).AsSpan().SequenceEqual(hardBytes), "Undo restores the other chart too");
        AssertEqual(vm.AllItems[0].OriginalName.Contains("dt1.48").ToString(), "True", "Undo updates list item names");
    }

    private static void TestDeselectClearsConflict(string root)
    {
        File.WriteAllBytes(Path.Combine(root, "a1.wav"), [1]);
        File.WriteAllBytes(Path.Combine(root, "a2.wav"), [2]);

        var vm = new MainViewModel();
        vm.AddPaths([root]);
        vm.UseRegex = true;
        vm.SearchText = @"a\d";
        vm.ReplaceText = "same";
        AssertTrue(vm.AllItems.All(x => x.HasConflict), "Two items to same target are conflicts");

        vm.AllItems[1].IsSelected = false;
        AssertTrue(!vm.AllItems[0].HasConflict, "Deselecting one side clears the conflict");
    }

    private static void TestConflictWithUnmodifiedItem(string root)
    {
        File.WriteAllBytes(Path.Combine(root, "a1.wav"), [1]);
        File.WriteAllBytes(Path.Combine(root, "a2.wav"), [2]);

        var vm = new MainViewModel();
        vm.AddPaths([root]);
        vm.SearchText = "a1";
        vm.ReplaceText = "a2";

        var a1 = vm.AllItems.Single(x => x.OriginalName == "a1.wav");
        var a2 = vm.AllItems.Single(x => x.OriginalName == "a2.wav");
        AssertTrue(a1.HasConflict, "Renaming into unmodified file triggers conflict");
        AssertTrue(!a2.HasConflict, "Unmodified target file itself is not marked as conflict");
    }

    private static void TestFilterFollowsNewNames(string root)
    {
        File.WriteAllBytes(Path.Combine(root, "kick.wav"), [1]);
        File.WriteAllBytes(Path.Combine(root, "snare.wav"), [2]);

        var vm = new MainViewModel();
        vm.AddPaths([root]);
        vm.FilterText = "zzz";
        AssertEqual(vm.DisplayItems.Count.ToString(), "0", "Filter hides non-matching items");

        // 필터는 새 이름도 검사하므로 치환 규칙이 바뀌면 표시 목록도 따라 바뀌어야 한다.
        vm.SearchText = "kick";
        vm.ReplaceText = "zzz";
        AssertEqual(vm.DisplayItems.Count.ToString(), "1", "Filter re-applies when replace rule changes new names");

        File.WriteAllBytes(Path.Combine(root, "드럼.wav".Normalize(NormalizationForm.FormD)), [3]);
        var macVm = new MainViewModel();
        macVm.AddPaths([root]);
        macVm.FilterText = "드럼";
        AssertEqual(macVm.DisplayItems.Count.ToString(), "1", "Filter finds decomposed file name");
    }

    private static void TestSelectAllAfterPartialDeselect(string root)
    {
        File.WriteAllBytes(Path.Combine(root, "k1.wav"), [1]);
        File.WriteAllBytes(Path.Combine(root, "k2.wav"), [2]);

        var vm = new MainViewModel();
        vm.AddPaths([root]);
        AssertTrue(vm.IsAllSelected, "IsAllSelected starts true when all items selected");

        vm.AllItems[0].IsSelected = false;
        AssertTrue(!vm.IsAllSelected, "Partial deselect updates IsAllSelected to false");

        vm.SelectAll();
        AssertTrue(vm.AllItems.All(x => x.IsSelected), "SelectAll re-selects all items after partial deselect");
        AssertTrue(vm.IsAllSelected, "IsAllSelected returns to true after SelectAll");
    }

    private static void TestInclusionTogglesLiveSync(string root)
    {
        string sub = Path.Combine(root, "sub");
        Directory.CreateDirectory(sub);
        File.WriteAllBytes(Path.Combine(root, "top.wav"), [1]);
        File.WriteAllBytes(Path.Combine(root, "cover.png"), [2]);
        File.WriteAllBytes(Path.Combine(sub, "deep.wav"), [3]);

        var vm = new MainViewModel();
        vm.AddPaths([root]);
        AssertEqual(vm.OriginalCount.ToString(), "2", "Default options load 2 WAV files");

        vm.OnlyWavFiles = false;
        AssertEqual(vm.OriginalCount.ToString(), "3", "Disabling OnlyWavFiles discovers non-WAV files live");
        AssertTrue(vm.AllItems.All(x => x.IsSelected), "All 3 files selected when OnlyWavFiles is false");

        vm.OnlyWavFiles = true;
        AssertTrue(!vm.AllItems.Single(x => x.OriginalName == "cover.png").IsSelected, "Enabling OnlyWavFiles unselects cover.png");

        vm.IncludeFolders = true;
        AssertTrue(vm.AllItems.Any(x => x.IsDirectory && x.OriginalName == "sub"), "Enabling IncludeFolders adds subdirectories live");

        vm.IncludeSubfolders = false;
        AssertTrue(!vm.AllItems.Single(x => x.OriginalName == "deep.wav").IsSelected, "Disabling IncludeSubfolders unselects nested files");
        AssertTrue(vm.AllItems.Single(x => x.OriginalName == "top.wav").IsSelected, "Top-level WAV stays selected");
    }

    // 창에서처럼 이어지는 작업이 한 스레드의 대기열로 돌아오게 한다. 비동기 경로는 이 문맥이 있을 때만 쓰인다.
    private sealed class QueueContext : System.Threading.SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<Action> _queue = [];

        public override void Post(System.Threading.SendOrPostCallback d, object? state) => _queue.Add(() => d(state));

        public void RunUntil(Func<bool> done, string what)
        {
            var limit = System.Diagnostics.Stopwatch.StartNew();
            while (!done())
            {
                if (limit.Elapsed > TimeSpan.FromSeconds(20)) throw new TimeoutException(what);
                if (_queue.TryTake(out var action, 20)) action();
            }
        }

        public static void Use(Action<QueueContext> body)
        {
            var previous = System.Threading.SynchronizationContext.Current;
            var context = new QueueContext();
            SetSynchronizationContext(context);
            try { body(context); }
            finally { SetSynchronizationContext(previous); }
        }
    }

    private static void TestApplyRightAfterTypingUsesLatestText(string root)
    {
        for (int i = 0; i < 120; i++) File.WriteAllBytes(Path.Combine(root, $"kick_{i:000}.wav"), [1]);

        QueueContext.Use(ui =>
        {
            var vm = new MainViewModel();
            var add = vm.AddPathsAsync([root]);
            ui.RunUntil(() => add.IsCompleted, "add");
            vm.SearchText = "kick";
            vm.ReplaceText = "snare";
            ui.RunUntil(() => vm.RenamedCount == 120, "preview");

            vm.ReplaceText = "snare2";
            var apply = vm.ApplyRenameAsync();
            ui.RunUntil(() => apply.IsCompleted, "apply");
        });

        AssertEqual(Directory.GetFiles(root, "snare2_*.wav").Length.ToString(), "120", "Apply right after typing uses the latest text");
    }

    private static void TestExcludedItemsAreUnselectedBeforeRescan(string root)
    {
        string sub = Path.Combine(root, "kick_sub");
        Directory.CreateDirectory(sub);
        File.WriteAllBytes(Path.Combine(root, "kick_a.wav"), [1]);
        File.WriteAllBytes(Path.Combine(sub, "kick_b.wav"), [2]);

        QueueContext.Use(ui =>
        {
            var vm = new MainViewModel { IncludeFolders = true };
            var add = vm.AddPathsAsync([root]);
            ui.RunUntil(() => add.IsCompleted, "add");
            vm.SearchText = "kick";
            vm.ReplaceText = "snare";
            AssertTrue(vm.AllItems.Any(x => x.IsDirectory && x.IsSelected), "Folders start selected");

            vm.IncludeFolders = false;
            AssertTrue(!vm.AllItems.Any(x => x.IsDirectory && x.IsSelected), "Folders are unselected without waiting for the rescan");
            var apply = vm.ApplyRenameAsync();
            ui.RunUntil(() => apply.IsCompleted && !vm.IsBusy, "apply");

            // 다시 찾기가 이름을 바꾸기 전 경로를 목록에 넣지 않는다.
            vm.OnlyWavFiles = false;
            File.WriteAllBytes(Path.Combine(root, "late.png"), [3]);
            vm.IncludeSubfolders = false;
            vm.IncludeSubfolders = true;
            ui.RunUntil(() => vm.AllItems.Any(x => x.OriginalName == "late.png"), "rescan");
            AssertTrue(vm.AllItems.All(x => File.Exists(x.FullPath) || Directory.Exists(x.FullPath)), "Rescan adds no stale paths");
        });

        AssertTrue(Directory.Exists(sub), "Excluded folder keeps its name");
        AssertTrue(File.Exists(Path.Combine(sub, "snare_b.wav")), "Included file is renamed");
    }

    private static void TestRemoveNonWavAndClearAll(string root)
    {
        File.WriteAllBytes(Path.Combine(root, "a.wav"), [1]);
        File.WriteAllBytes(Path.Combine(root, "b.png"), [2]);

        var vm = new MainViewModel { OnlyWavFiles = false };
        vm.AddPaths([root]);
        AssertEqual(vm.OriginalCount.ToString(), "2", "Loaded wav and png");

        vm.RemoveNonWavFiles();
        AssertEqual(vm.OriginalCount.ToString(), "1", "RemoveNonWavFiles leaves only wav");
        AssertEqual(vm.AllItems[0].OriginalName, "a.wav", "Remaining item is wav");

        // 회귀 방지: 제거할 비-WAV 항목이 없을 때도 체크박스 이벤트 구독이 유지되어야 한다.
        vm.RemoveNonWavFiles();
        vm.AllItems[0].IsSelected = false;
        AssertTrue(!vm.IsAllSelected, "Selection tracking survives no-op RemoveNonWavFiles");
        vm.AllItems[0].IsSelected = true;
        AssertTrue(vm.IsAllSelected, "Reselection updates IsAllSelected after no-op RemoveNonWavFiles");

        vm.ClearAll();
        AssertEqual(vm.OriginalCount.ToString(), "0", "ClearAll empties AllItems");
        AssertEqual(vm.DisplayItems.Count.ToString(), "0", "ClearAll empties DisplayItems");
        AssertTrue(!vm.IsAllSelected, "ClearAll updates IsAllSelected to false");

        vm.IsBusy = true;
        AssertTrue(!vm.ApplyRenameCommand.CanExecute(null), "ApplyRenameCommand disabled while IsBusy");
        AssertTrue(!vm.UndoRenameCommand.CanExecute(null), "UndoRenameCommand disabled while IsBusy");
        vm.IsBusy = false;
    }

    private static void TestMcpEndToEnd(string root)
    {
        string s1 = Path.Combine(root, "1번 씬");
        string s2 = Path.Combine(root, "2번 씬");
        Directory.CreateDirectory(s1);
        Directory.CreateDirectory(s2);
        File.WriteAllBytes(Path.Combine(s1, "kick_dt1.48.wav"), [1]);
        File.WriteAllBytes(Path.Combine(s2, "snare_dt1.48.wav"), [2]);
        string bms = Path.Combine(root, "hwa2.bms");
        File.WriteAllText(bms, "#WAV01 1번 씬\\kick_dt1.48.wav\n#WAV02 2번 씬\\snare_dt1.48.wav\n", new UTF8Encoding(false));

        static List<JsonObject> CallMcp(params JsonObject[] requests)
        {
            string payload = string.Join("\n", requests.Select(r => r.ToJsonString())) + "\n";
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(payload));
            using var output = new MemoryStream();
            using var server = new McpServer(input, output, TextWriter.Null);
            server.RunAsync().GetAwaiter().GetResult();
            AssertTrue(input.CanRead, "McpServer leaves input stream open after RunAsync");

            output.Position = 0;
            using var reader = new StreamReader(output, new UTF8Encoding(false));
            var responses = new List<JsonObject>();
            while (reader.ReadLine() is { } line)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    responses.Add(JsonNode.Parse(line)!.AsObject());
            }
            return responses;
        }

        static JsonObject ToolCall(int id, string name, JsonObject arguments) => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = name, ["arguments"] = arguments }
        };

        static JsonObject ParseToolText(JsonObject response)
        {
            string text = response["result"]!["content"]![0]!["text"]!.GetValue<string>();
            return JsonNode.Parse(text)!.AsObject();
        }

        var initRes = CallMcp(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "initialize",
            ["params"] = new JsonObject { ["protocolVersion"] = "2025-11-25" }
        }).Single();
        AssertEqual(initRes["result"]!["serverInfo"]!["name"]!.GetValue<string>(), "wav-bms-renamer", "MCP initialize returns server name");

        AssertEqual(initRes["result"]!["serverInfo"]!["version"]!.GetValue<string>(), AppInfo.Version, "MCP initialize reports assembly version");

        var badInit = CallMcp(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 90,
            ["method"] = "initialize",
            ["params"] = new JsonObject { ["protocolVersion"] = 123 }
        }).Single();
        AssertEqual((badInit["result"] != null).ToString(), "True", "MCP initialize tolerates non-string protocolVersion");

        var badCall = CallMcp(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 91,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = 5 }
        }).Single();
        AssertEqual(badCall["error"]!["code"]!.GetValue<int>().ToString(), "-32602", "MCP tools/call with non-string name is a params error");

        var unknownCall = CallMcp(ToolCall(92, "unknown_tool", new JsonObject())).Single();
        AssertEqual(unknownCall["error"]!["code"]!.GetValue<int>().ToString(), "-32601", "MCP tools/call with unknown tool returns method not found");

        var listRes = CallMcp(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 2, ["method"] = "tools/list" }).Single();
        AssertEqual(listRes["result"]!["tools"]!.AsArray().Count.ToString(), "4", "MCP tools/list returns 4 tools");

        var scanJson = ParseToolText(CallMcp(ToolCall(3, "scan_wav_assets", new JsonObject { ["directory"] = root })).Single());
        AssertEqual(scanJson["total_wav_count"]!.GetValue<int>().ToString(), "2", "MCP scan_wav_assets finds 2 WAVs");
        AssertEqual(scanJson["missing_wav_files_count"]!.GetValue<int>().ToString(), "0", "MCP scan_wav_assets reports 0 missing before rename");

        var previewJson = ParseToolText(CallMcp(ToolCall(4, "preview_rename", new JsonObject
        {
            ["directory"] = root,
            ["search_text"] = "_dt1.48",
            ["replace_text"] = "_dt1.50"
        })).Single());
        AssertEqual(previewJson["applied_to_disk"]!.GetValue<bool>().ToString(), "False", "MCP preview_rename does not modify disk");
        AssertEqual(previewJson["modified_count"]!.GetValue<int>().ToString(), "2", "MCP preview_rename simulates 2 renames");
        AssertTrue(File.Exists(Path.Combine(s1, "kick_dt1.48.wav")), "Original file remains after MCP preview");

        // 잘못된 method 타입(숫자)이 와도 서버가 죽지 않고 이어서 응답해야 한다.
        var badMethod = CallMcp(
            new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 90, ["method"] = 123 },
            new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 91, ["method"] = "ping" });
        AssertTrue(badMethod.Any(r => r["id"]?.GetValue<int>() == 91), "MCP survives non-string method and answers next request");

        // 이름이 바뀌지 않는 기존 파일 자리로 가는 변경은 미리보기 단계에서 충돌로 보고된다.
        File.WriteAllBytes(Path.Combine(s1, "kick_dt1.99.wav"), [9]);
        var conflictJson = ParseToolText(CallMcp(ToolCall(40, "preview_rename", new JsonObject
        {
            ["directory"] = s1,
            ["search_text"] = "_dt1.48",
            ["replace_text"] = "_dt1.99"
        })).Single());
        AssertEqual(conflictJson["conflict_count"]?.GetValue<int>().ToString() ?? "0", "1", "MCP preview reports conflict with existing unmoved file");
        File.Delete(Path.Combine(s1, "kick_dt1.99.wav"));

        // 틀린 인자로는 디스크를 건드리지 않는다. replace_text를 잘못 적으면 빈 글자로 바꾸라는 뜻이 되어 이름이 지워졌었다.
        foreach (var (label, name, value) in new (string, string, JsonNode?)[]
        {
            ("unknown argument", "replaceText", "_dt1.50"),
            ("non-string replace_text", "replace_text", 150),
            ("unknown scope", "scope", "FileName"),
            ("numeric enum", "formatting", "3"),
            ("non-boolean use_regex", "use_regex", "yes")
        })
        {
            var wrong = CallMcp(ToolCall(41, "apply_rename", new JsonObject
            {
                ["directory"] = root, ["search_text"] = "_dt1.48", [name] = value
            })).Single();
            AssertEqual((wrong["result"]!["isError"]?.GetValue<bool>() == true).ToString(), "True", $"MCP apply_rename rejects {label}");
        }
        AssertTrue(File.Exists(Path.Combine(s1, "kick_dt1.48.wav")) && File.Exists(Path.Combine(s2, "snare_dt1.48.wav")), "Rejected MCP calls leave files untouched");

        var missing = CallMcp(ToolCall(42, "apply_rename", new JsonObject { ["directory"] = root })).Single();
        AssertTrue(missing["result"]!["content"]![0]!["text"]!.GetValue<string>().Contains("search_text"), "MCP names the missing required argument");

        var lenient = ParseToolText(CallMcp(ToolCall(43, "preview_rename", new JsonObject
        {
            ["directory"] = root, ["search_text"] = "KICK", ["replace_text"] = "kick2", ["match_case"] = "false", ["scope"] = "nameonly", ["bms_path"] = null
        })).Single());
        AssertEqual(lenient["modified_count"]!.GetValue<int>().ToString(), "1", "MCP still accepts boolean text, enum case and null");

        // 경로를 고르지 않으면 같은 폴더의 다른 난이도 채보도 함께 맞춘다.
        string otherChart = Path.Combine(Path.GetDirectoryName(bms)!, "zz_hard.bms");
        File.WriteAllText(otherChart, "#WAV0A 1번 씬\\kick_dt1.48.wav\n", new UTF8Encoding(false));
        var applyJson = ParseToolText(CallMcp(ToolCall(5, "apply_rename", new JsonObject
        {
            ["directory"] = root,
            ["search_text"] = "_dt1.48",
            ["replace_text"] = "_dt1.50"
        })).Single());
        AssertEqual(applyJson["success_count"]!.GetValue<int>().ToString(), "2", "MCP apply_rename renames 2 files");
        AssertEqual(applyJson["bms_synced_lines"]!.GetValue<int>().ToString(), "3", "MCP apply_rename syncs 3 lines across 2 charts");
        AssertEqual(applyJson["bms_synced_files"]!.AsArray().Count.ToString(), "2", "MCP apply_rename lists both synced charts");
        AssertTrue(File.ReadAllText(otherChart).Contains("kick_dt1.50.wav"), "MCP apply_rename keeps the other chart in sync");
        File.Delete(otherChart);
        AssertTrue(File.Exists(Path.Combine(s1, "kick_dt1.50.wav")), "MCP apply_rename created renamed file");

        var syncJson = ParseToolText(CallMcp(ToolCall(6, "sync_bms_chart", new JsonObject
        {
            ["bms_path"] = bms,
            ["replacements"] = new JsonObject { ["2번 씬\\snare_dt1.50.wav"] = "2번 씬\\snare_final.wav" }
        })).Single());
        AssertEqual(syncJson["synced_lines"]!.GetValue<int>().ToString(), "1", "MCP sync_bms_chart updates 1 relative line");
        AssertTrue(File.ReadAllText(bms).Contains("#WAV02 2번 씬\\snare_final.wav"), "MCP sync_bms_chart persisted relative path change");

        // 존재하지 않는 bms_path를 명시하면 다른 BMS로 조용히 대체하지 않고 오류를 돌려줘야 한다.
        var badBms = CallMcp(ToolCall(60, "apply_rename", new JsonObject
        {
            ["directory"] = root,
            ["search_text"] = "_dt1.50",
            ["replace_text"] = "_dt1.60",
            ["bms_path"] = Path.Combine(root, "does_not_exist.bms")
        })).Single();
        AssertEqual((badBms["result"]!["isError"]?.GetValue<bool>() == true).ToString(), "True", "MCP rejects nonexistent explicit bms_path");
        AssertTrue(File.Exists(Path.Combine(s1, "kick_dt1.50.wav")), "Rejected nonexistent bms_path leaves files untouched");

        // 대상 경로에 같은 이름의 폴더가 이미 있어도 미리보기에서 충돌로 감지해야 한다.
        string dirCollision = Path.Combine(s1, "kick_dir_collision.wav");
        Directory.CreateDirectory(dirCollision);
        var dirConflictJson = ParseToolText(CallMcp(ToolCall(61, "preview_rename", new JsonObject
        {
            ["directory"] = s1,
            ["search_text"] = "kick_dt1.50",
            ["replace_text"] = "kick_dir_collision"
        })).Single());
        AssertEqual(dirConflictJson["conflict_count"]?.GetValue<int>().ToString() ?? "0", "1", "MCP preview detects conflict with existing directory");
        Directory.Delete(dirCollision);

        // 상대 경로는 서버가 켜진 폴더 기준이라 엉뚱한 파일을 바꿀 수 있어 네 도구 모두 거절한다.
        foreach (var (tool, arguments) in new (string, JsonObject)[]
        {
            ("scan_wav_assets", new JsonObject { ["directory"] = ".." }),
            ("preview_rename", new JsonObject { ["directory"] = ".", ["search_text"] = "a" }),
            ("apply_rename", new JsonObject { ["directory"] = ".", ["search_text"] = "없는글자", ["replace_text"] = "b" }),
            ("sync_bms_chart", new JsonObject { ["bms_path"] = "chart.bms", ["replacements"] = new JsonObject { ["a.wav"] = "b.wav" } })
        })
        {
            var relative = CallMcp(ToolCall(62, tool, arguments)).Single()["result"]!;
            AssertTrue(relative["isError"]?.GetValue<bool>() == true
                && relative["content"]![0]!["text"]!.GetValue<string>().Contains("전체 경로"), $"MCP {tool} rejects relative path");
        }

        // RunAsync는 취소 토큰이 발동해도 예외 없이 정상 종료해야 한다.
        using (var cts = new System.Threading.CancellationTokenSource())
        {
            cts.Cancel();
            using var cancelIn = new MemoryStream();
            using var cancelOut = new MemoryStream();
            using var cancelServer = new McpServer(cancelIn, cancelOut, TextWriter.Null);
            AssertEqual(cancelServer.RunAsync(cts.Token).GetAwaiter().GetResult().ToString(), "0", "McpServer exits cleanly on cancellation");
        }
    }

    private static void WithTempDir(Action<string> test)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"prtest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try { test(dir); }
        finally { try { Directory.Delete(dir, true); } catch { /* 임시 폴더 */ } }
    }

    private static void AssertTrue(bool condition, string testName)
        => AssertEqual(condition ? "true" : "false", "true", testName);

    private static void AssertThrows<TException>(Action action, string testName) where TException : Exception
    {
        try { action(); }
        catch (TException) { AssertTrue(true, testName); return; }
        AssertTrue(false, testName);
    }

    private static void AssertEqual(string actual, string expected, string testName)
    {
        if (actual != expected)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[FAIL] {testName} - Expected: '{expected}', Got: '{actual}'");
            Console.ResetColor();
            Environment.Exit(1);
        }

        _passed++;
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[PASS] {testName}");
        Console.ResetColor();
    }
}
