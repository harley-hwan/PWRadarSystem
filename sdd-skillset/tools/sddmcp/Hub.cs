using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using SddCheck;
using SddRun;

namespace SddMcp;

public sealed class ServerOptions
{
    public string Work = "";
    public string? Skills;
    public bool ReadOnly;
    /// <summary>도구 결과 하나의 최대 글자 수. 넘으면 자르고 이어 볼 offset을 알려 준다(로컬 모델의 컨텍스트 보호).</summary>
    public int MaxChars = 12000;
}

/// <summary>한 번 읽은 작업 폴더. 입력 파일이 바뀌면 다시 읽는다.</summary>
public sealed class Ctx
{
    public Workspace Ws = null!;
    public Runner? R;
    public string? RunnerError;           // 설계 지도·템플릿 사양이 없어 작성 단위를 만들 수 없는 까닭
    public List<string> Watch = new();
    public long Stamp;
    public Runner Need() => R ?? throw new McpException(RunnerError ?? "작성 단위를 만들 수 없음");
}

/// <summary>서버 전체가 함께 쓰는 상태: 작업 폴더(시작할 때 정해지고 도구로는 바꿀 수 없다), 읽기 캐시, 배경 작업 하나.</summary>
public sealed class Hub
{
    public readonly ServerOptions Opt;
    public string Work => Opt.Work;
    readonly object gate = new();
    Ctx? ctx;

    public Hub(ServerOptions opt) { Opt = opt; }

    // ------------------------------------------------------------------ 작업 폴더 읽기

    public Ctx Load()
    {
        lock (gate)
        {
            if (ctx != null && StampOf(ctx.Watch) == ctx.Stamp) return ctx;
            var c = new Ctx();
            try { c.R = new Runner(Work, Opt.Skills, TextWriter.Null); c.Ws = c.R.Ws; }
            catch (ArgumentException e) { c.RunnerError = e.Message; c.Ws = Workspace.Load(Work, null, new()); }
            c.Watch = WatchList(c);
            c.Stamp = StampOf(c.Watch);
            return ctx = c;
        }
    }

    /// <summary>골격·프롬프트 생성기는 내부 버퍼를 함께 쓰므로 한 번에 하나씩 부른다.</summary>
    public T WithRunner<T>(Func<Runner, T> f) { var c = Load(); lock (gate) return f(c.Need()); }

    List<string> WatchList(Ctx c)
    {
        var l = new List<string>();
        foreach (var rel in new[] { "project.yaml", "10_template/template_spec.json", "20_code/files.jsonl", "20_code/symbols.jsonl", "20_code/calls.jsonl",
                     "25_facts/facts.jsonl", "25_facts/confirmed_defects.yaml", "30_evidence/evidence.jsonl", "40_design/design_map.yaml" })
            l.Add(Path.Combine(Work, rel));
        foreach (var f in c.Ws.Files.Keys) if (SourcePath(c.Ws, f) is string p) l.Add(p);
        if (c.R != null)
            foreach (var d in new[] { "prompts", "references", "examples" })
            {
                string dir = c.R.Cfg.Skill("skills", "sdd-section-writer", d);
                if (Directory.Exists(dir)) l.AddRange(Directory.GetFiles(dir, "*.md"));
            }
        return l;
    }

    static long StampOf(List<string> files)
    {
        var h = new HashCode();
        foreach (var f in files) { var i = new FileInfo(f); h.Add(i.Exists ? i.LastWriteTimeUtc.Ticks : 0); h.Add(i.Exists ? i.Length : -1); }
        return h.ToHashCode();
    }

    /// <summary>색인된 소스 파일의 실제 경로. 소스 루트 밖을 가리키면(.. 또는 링크) null.</summary>
    public static string? SourcePath(Workspace ws, string rel)
    {
        foreach (var root in ws.SourceRoots)
        {
            string r = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string p = Path.GetFullPath(Path.Combine(r, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!p.StartsWith(r, StringComparison.OrdinalIgnoreCase) || !File.Exists(p)) continue;
            if (LinksOut(r, p)) continue;
            return p;
        }
        return null;
    }

    /// <summary>루트 아래 경로의 어느 단계든 링크(심볼릭 링크·정션)가 루트 밖을 가리키는가.</summary>
    static bool LinksOut(string root, string full)
    {
        string cur = root.TrimEnd(Path.DirectorySeparatorChar);
        foreach (var part in full.Substring(root.Length).Split(Path.DirectorySeparatorChar))
        {
            cur = Path.Combine(cur, part);
            FileSystemInfo i = Directory.Exists(cur) ? new DirectoryInfo(cur) : new FileInfo(cur);
            if (i.LinkTarget == null) continue;
            if (i.ResolveLinkTarget(true) is not { } t || !Path.GetFullPath(t.FullName).StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ 원고

    public string MsDir => Path.Combine(Work, "50_manuscript");

    /// <summary>order.txt에 적힌 원고 파일(조립 순서).</summary>
    public List<string> Order()
    {
        string p = Path.Combine(MsDir, "order.txt");
        return File.Exists(p) ? File.ReadAllLines(p, Encoding.UTF8).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList() : new();
    }

    /// <summary>order.txt에 작성 단위가 아닌 파일이 있으면(사람이 장별로 쓴 원고) 작성 도구가 order.txt를 덮어쓰지 않게 막는다.</summary>
    public List<string> ForeignFiles(Runner r) { var known = r.Plan.Select(u => u.File).ToHashSet(StringComparer.OrdinalIgnoreCase); return Order().Where(f => !known.Contains(f)).ToList(); }

    public void NeedOwnManuscript(Runner r)
    {
        var x = ForeignFiles(r);
        if (x.Count > 0) throw new McpException($"이 작업 폴더의 원고는 작성 단위별 파일이 아니라 사람이 나눈 파일이다({x[0]} 등 {x.Count}개). 단위로 다시 쓰면 조립 순서(order.txt)가 바뀌므로 막는다. 내용은 manuscript_edit로 고친다.");
    }

    /// <summary>고치기 전 원고를 45_units/_backup/&lt;시각&gt;/에 남긴다(되돌리기용).</summary>
    public string? Backup(string file)
    {
        string src = Path.Combine(MsDir, file);
        if (!File.Exists(src)) return null;
        string dst = Path.Combine(Work, "45_units", "_backup", DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"), file);
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        File.Copy(src, dst, true);
        return Path.GetRelativePath(Work, dst).Replace('\\', '/');
    }

    // ------------------------------------------------------------------ 결과 글

    /// <summary>offset이 없는 도구용: 너무 길면 자르고, 나머지를 보는 방법(hint)을 알려 준다.</summary>
    public string Cut(string text, string hint)
    {
        if (text.Length <= Opt.MaxChars) return text;
        int nl = text.LastIndexOf('\n', Opt.MaxChars - 1);
        return text.Substring(0, nl > Opt.MaxChars / 2 ? nl : Opt.MaxChars) + $"\n…(길어서 자름. {hint})";
    }

    /// <summary>긴 글을 줄 경계에서 잘라 준다.</summary>
    public string Page(string text, int offset)
    {
        if (offset < 0) offset = 0;
        if (offset > 0 && offset >= text.Length) throw new McpException($"offset {offset}이 전체 길이 {text.Length}자를 넘음");
        int len = Math.Min(Opt.MaxChars, text.Length - offset);
        if (offset + len < text.Length) { int nl = text.LastIndexOf('\n', offset + len - 1, len); if (nl > offset + len / 2) len = nl - offset + 1; }
        string s = text.Substring(offset, len);
        return offset + len < text.Length ? s.TrimEnd('\n') + $"\n…(전체 {text.Length}자 중 {offset}~{offset + len}. 이어 보려면 offset={offset + len})" : s;
    }

    public static string Short(string s, int n) { s = s.Replace('\n', ' ').Trim(); return s.Length > n ? s.Substring(0, n) + "…" : s; }

    // ------------------------------------------------------------------ 배경 작업(원고 작성)

    public Job? Current;
    int jobNo;

    public Job StartJob(string title, int total, Action<Job> body)
    {
        lock (gate)
        {
            EnsureIdle();
            var j = new Job { Id = $"W{++jobNo}", Title = title, Total = total };
            Current = j;
            new Thread(() =>
            {
                try { body(j); j.State = j.Cancel.IsCancellationRequested ? "중단됨" : "끝남"; }
                catch (Exception e) { j.Error = e.Message; j.State = "오류"; }
                j.End = DateTime.Now;
                j.Done.TrySetResult();
            }) { IsBackground = true, Name = "sdd-write" }.Start();
            return j;
        }
    }

    /// <summary>
    /// 오래 걸릴 수 있는 일을 배경에서 하고 waitSec초까지만 기다린다. MCP 클라이언트의 도구 시간 제한(보통 60초)에 걸리지 않게 하기 위해서이다.
    /// </summary>
    public async Task<string> RunJob(string title, int total, int waitSec, CancellationToken ct, Action<Job> body)
    {
        var j = StartJob(title, total, body);
        await Wait(j, waitSec, ct);
        return Answer(j);
    }

    public static async Task Wait(Job j, int sec, CancellationToken ct)
    {
        if (sec > 0 && j.Running) await Task.WhenAny(j.Done.Task, Task.Delay(TimeSpan.FromSeconds(Math.Min(sec, 50)), ct));
    }

    public string Answer(Job j, int lines = 8)
    {
        if (j.Running) return j.Describe(lines) + "\n아직 진행 중이다. job_status(wait_seconds=40)로 다시 확인한다.";
        if (j.Error != null) throw new McpException(j.Describe(lines));
        return Cut(j.Result.Length > 0 ? j.Result : j.Describe(lines), "전체는 verify_report 또는 unit_list로 본다");
    }

    public void EnsureIdle()
    {
        if (Current is { Running: true } c) throw new McpException($"작업 {c.Id}({c.Title})이(가) 진행 중이다. job_status로 확인하고 끝난 뒤 다시 부르거나 job_cancel로 멈춘다.");
    }

    // ------------------------------------------------------------------ sddgen(별도 프로세스)

    /// <summary>sddgen은 System.Drawing(Windows 전용)을 쓰고 표준 출력에 쓰므로 따로 띄운다. 표준 입력은 MCP 통신과 섞이지 않게 닫는다.</summary>
    public (int Code, string Out) Sddgen(params string[] args)
    {
        string? exe = null, dll = null;
        string? root = Load().R?.Cfg.SkillsDir ?? Opt.Skills;
        foreach (var d in new[] { AppContext.BaseDirectory, root != null ? Path.Combine(root, "bin") : null })
            if (d != null && File.Exists(Path.Combine(d, "sddgen.exe"))) { exe = Path.Combine(d, "sddgen.exe"); break; }
        if (exe == null && root != null && Directory.Exists(Path.Combine(root, "tools", "sddgen", "bin")))
            dll = Directory.GetFiles(Path.Combine(root, "tools", "sddgen", "bin"), "sddgen.dll", SearchOption.AllDirectories).FirstOrDefault();
        if (exe != null) return Exec(exe, args, 300);
        if (dll != null) return Exec("dotnet", args.Prepend(dll), 300);
        throw new McpException("sddgen 실행 파일이 없음. 스킬 세트의 bin 폴더를 확인하거나 sdd.cmd build-tools를 실행한다");
    }

    /// <summary>한글(한컴오피스)로 SDD.hwpx를 .hwp로 저장하는 스크립트. 한글이 없으면 스크립트가 까닭을 적고 끝난다.</summary>
    public (int Code, string Out) HwpSave(string hwpx)
    {
        string root = Load().R?.Cfg.SkillsDir ?? Opt.Skills ?? throw new McpException("스킬 세트 폴더를 찾지 못함");
        string ps = Path.Combine(root, "tools", "hwp-save.ps1");
        if (!OperatingSystem.IsWindows() || !File.Exists(ps)) throw new McpException("hwp 저장은 Windows와 tools/hwp-save.ps1이 필요");
        return Exec("powershell.exe", new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", ps, "-Path", hwpx }, 960);
    }

    static (int Code, string Out) Exec(string file, IEnumerable<string> args, int timeoutSec)
    {
        var psi = new ProcessStartInfo(file) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        psi.Environment.Remove("SDD_MCP_TOKEN"); psi.Environment.Remove("SDD_LLM_API_KEY");   // 자식 프로세스에 필요 없는 비밀 값
        foreach (var a in args) psi.ArgumentList.Add(a);
        string name = Path.GetFileNameWithoutExtension(file);
        using var p = Process.Start(psi) ?? throw new McpException($"{name}을(를) 실행하지 못함");
        p.StandardInput.Close();
        var so = p.StandardOutput.ReadToEndAsync(); var se = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutSec * 1000)) { p.Kill(true); throw new McpException($"{name}이(가) {timeoutSec / 60}분 안에 끝나지 않아 멈춤"); }
        p.WaitForExit();
        return (p.ExitCode, (so.Result + se.Result).Replace("\r\n", "\n").Trim());
    }
}

public sealed class Job
{
    public string Id = "", Title = "", State = "진행 중";
    public int Total, Ok, Failed;
    public DateTime Start = DateTime.Now;
    public DateTime? End;
    public string? Error;
    public string Result = "";                    // 끝났을 때 도구가 돌려줄 글
    public readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public readonly CancellationTokenSource Cancel = new();
    public LineWriter Log = new();
    public bool Running => End == null;
    public TimeSpan Elapsed => (End ?? DateTime.Now) - Start;

    static string Span(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}시간 {t.Minutes}분" : t.TotalMinutes >= 1 ? $"{t.Minutes}분 {t.Seconds}초" : $"{t.TotalSeconds:0}초";

    public string Describe(int lines, string? state = null)
    {
        int done = Ok + Failed;
        var sb = new StringBuilder();
        sb.Append($"작업 {Id} [{(state != null ? state : Running && Cancel.IsCancellationRequested ? "멈추는 중(진행 중인 단위를 마치는 대로)" : State)}] {Title}\n");
        sb.Append(Total > 0 ? $"단위 {done}/{Total}(통과 {Ok}, 실패 {Failed}), 경과 {Span(Elapsed)}" : $"경과 {Span(Elapsed)}");
        if (Running && state == null && !Cancel.IsCancellationRequested && done > 0 && done < Total) sb.Append($", 남은 시간 약 {Span(Elapsed / done * (Total - done))}");
        sb.Append('\n');
        if (Error != null) sb.Append($"오류: {Error}\n");
        var tail = Log.Tail(lines);
        if (tail.Count > 0) sb.Append("최근 출력:\n").Append(string.Join("\n", tail.Select(l => "  " + l))).Append('\n');
        return sb.ToString().TrimEnd();
    }
}

/// <summary>하네스 출력을 줄 단위로 모은다(여러 스레드에서 써도 된다).</summary>
public sealed class LineWriter : TextWriter
{
    readonly List<string> lines = new();
    readonly StringBuilder cur = new();
    public override Encoding Encoding => Encoding.UTF8;
    public override void Write(char c)
    {
        lock (lines)
        {
            if (c == '\r') return;
            if (c != '\n') { cur.Append(c); return; }
            lines.Add(cur.ToString()); cur.Clear();
            if (lines.Count > 5000) lines.RemoveRange(0, 1000);
        }
    }
    public override void Write(string? s) { if (s != null) lock (lines) foreach (char c in s) Write(c); }
    public override void WriteLine(string? s) { lock (lines) { Write(s); Write('\n'); } }
    public List<string> Tail(int n)
    {
        lock (lines) { var l = lines.Where(x => x.Length > 0).TakeLast(n).ToList(); if (cur.Length > 0) l.Add(cur.ToString()); return l; }
    }
    public override string ToString() { lock (lines) return string.Join("\n", lines) + (cur.Length > 0 ? "\n" + cur : ""); }
}
