using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Domain.Resumes;

namespace NZCareerPilot.Application.Knowledge;

public static class Chunker
{
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    // Match contact labels and section headings in both English and Chinese.
    private static readonly Regex Contact = new(
        @"@|https?://|www\.|linkedin\.com|(?:\+?\d[\s().-]*){9,}|^(?:address|phone|email|mobile|地址|电话|邮箱)\s*[:：]",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    private static string? Heading(string title) => title.ToLowerInvariant() switch
    {
        "certifications" or "certificates" or "licenses" or "证书" or "资格证书" or "认证" => "Certifications",
        "personal profile" or "summary" or "professional summary" or "profile" or "自我评价" or "个人简介" => "Personal profile",
        "contact" or "contact details" or "references" or "联系方式" => "Skip",
        "技术技能" => "Technical skills",
        "教育经历" => "Education",
        "工作经验" => "Work experience",
        "项目" => "Projects",
        _ => ResumeParser.Heading(title) switch
        {
            "education" => "Education", "experience" => "Work experience",
            "skills" => "Technical skills", "projects" => "Projects", "" => "Other", _ => null
        }
    };

    public static Preview Split(ResumeVersion version)
    {
        var chunks = new List<Chunk>();
        var reviewed = version.ReviewedAt.HasValue;
        Read("Original text", version.OriginalText, "Other");
        if (reviewed)
        {
            Read("Education", version.Education, "Education");
            Read("Experience", version.Experience, "Work experience");
            Read("Projects", version.Projects, "Projects");
            Read("Skills", version.Skills, "Technical skills");
        }
        return new(Hash("v1:" + version.Id + JsonSerializer.Serialize(chunks)), chunks);

        void Read(string source, string value, string section)
        {
            int begin = -1, end = 0, firstLine = 1, offset = 0, number = 0;
            void Flush()
            {
                if (begin < 0) return;
                chunks.Add(new(chunks.Count + 1, section, source, firstLine, begin, value[begin..end]));
                begin = -1;
            }
            foreach (var raw in value.Split('\n'))
            {
                number++;
                var start = offset + raw.Length - raw.TrimStart().Length;
                offset += raw.Length + 1;
                var text = raw.Trim();
                if (source == "Original text")
                {
                    var colon = text.IndexOfAny([':', '：']);
                    if (Heading(colon < 0 ? text : text[..colon].Trim()) is { } next)
                    {
                        Flush();
                        section = next;
                        text = colon < 0 ? "" : text[(colon + 1)..].TrimStart();
                        start = offset - 1 - (raw.Length - raw.TrimEnd().Length) - text.Length;
                    }
                    if (section == "Skip" || reviewed && section is not ("Certifications" or "Personal profile")) continue;
                }
                if (text.Length == 0 || Contact.IsMatch(text)) { Flush(); continue; }
                var stop = start + text.Length;
                if (begin >= 0 && stop - begin > 900) Flush();
                while (stop - start > 1100)
                {
                    var cut = start + 1000;
                    var boundary = value.LastIndexOfAny([' ', '。', '.', '，'], cut, 240);
                    if (boundary > start) cut = boundary + 1;
                    if (char.IsLowSurrogate(value[cut])) cut--;
                    chunks.Add(new(chunks.Count + 1, section, source, number, start, value[start..cut]));
                    start = cut - 100;
                    if (char.IsLowSurrogate(value[start])) start++;
                }
                if (begin < 0) { begin = start; firstLine = number; }
                end = stop;
            }
            Flush();
        }
    }
}
