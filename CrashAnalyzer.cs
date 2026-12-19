using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace QidongqiPortable
{
    internal static class CrashAnalyzer
    {
        private static string Tail(string path)
        {
            if (String.IsNullOrEmpty(path) || !File.Exists(path)) return "";
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long length = Math.Min(file.Length, 4 * 1024 * 1024);
                    file.Seek(-length, SeekOrigin.End);
                    var data = new byte[(int)length];
                    int count = file.Read(data, 0, data.Length);
                    return Encoding.UTF8.GetString(data, 0, count);
                }
            }
            catch { return ""; }
        }

        private static void Add(List<string> items, string text)
        { if (!items.Contains(text)) items.Add(text); }

        public static string Analyze(string sessionLog, string gameDirectory, DateTime startedUtc)
        {
            var report = CrashLogExporter.NewCrashReport(gameDirectory, startedUtc);
            var text = Tail(sessionLog) + "\n" + Tail(Path.Combine(gameDirectory, "logs", "latest.log")) + "\n" + Tail(report);
            var findings = new List<string>();
            if (Regex.IsMatch(text, "OutOfMemoryError|Java heap space|GC overhead limit exceeded", RegexOptions.IgnoreCase))
                Add(findings, "可能是 Java 内存不足：检查实例内存分配、模组数量和材质/光影占用。");
            if (Regex.IsMatch(text, "UnsupportedClassVersionError|has been compiled by a more recent version", RegexOptions.IgnoreCase))
            {
                var match = Regex.Match(text, @"class file version\s+(\d+)", RegexOptions.IgnoreCase);
                int classVersion;
                var required = match.Success && Int32.TryParse(match.Groups[1].Value, out classVersion) && classVersion >= 45 ?
                    "，日志中的类版本约对应 Java " + (classVersion - 44) : "";
                Add(findings, "可能是 Java 版本过低或模组使用了更高版本 Java" + required + "。请核对游戏与模组的 Java 要求。");
            }
            if (Regex.IsMatch(text, "ModResolutionException|missing (?:required )?mod|requires .*mod|依赖.*缺失", RegexOptions.IgnoreCase))
                Add(findings, "可能缺少必需模组或版本不匹配：先到“模组管理”运行依赖检查。");
            if (Regex.IsMatch(text, "MixinApplyError|Mixin apply failed|InvalidMixinException", RegexOptions.IgnoreCase))
            {
                var match = Regex.Match(text, @"([A-Za-z0-9_.-]+\.mixins?\.json)", RegexOptions.IgnoreCase);
                Add(findings, "可能是 Mixin 冲突或模组版本不兼容" +
                    (match.Success ? "；相关配置：" + match.Groups[1].Value : "") + "。");
            }
            if (Regex.IsMatch(text, "NoClassDefFoundError|ClassNotFoundException", RegexOptions.IgnoreCase))
                Add(findings, "可能缺少类或依赖 JAR，也可能是模组版本不兼容；需结合下方异常链确认。");
            var suspected = Regex.Match(text, @"Suspected Mods?:\s*([^\r\n]+)", RegexOptions.IgnoreCase);
            if (suspected.Success && !String.IsNullOrWhiteSpace(suspected.Groups[1].Value))
                Add(findings, "崩溃报告标注的疑似模组：" + suspected.Groups[1].Value.Trim());
            var causes = Regex.Matches(text, @"(?m)^\s*Caused by:\s*([^\r\n]{1,200})")
                .Cast<Match>().Select(match => match.Groups[1].Value.Trim()).Distinct().Take(3).ToList();
            foreach (var cause in causes) Add(findings, "异常线索：" + cause);
            if (findings.Count == 0)
                findings.Add("暂时无法从日志确定原因。建议导出日志，重点检查末尾的异常链和崩溃报告。");
            return "初步诊断（仅供排查，不能保证准确）：\n\n" + String.Join("\n", findings.Take(7).ToArray());
        }
    }
}
