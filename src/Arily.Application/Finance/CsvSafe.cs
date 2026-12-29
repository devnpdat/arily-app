using System;
using System.IO;
using System.Text;
using Volo.Abp.Content;

namespace Arily.Finance;

/// <summary>Helper xuất CSV: escape chuẩn, chặn formula injection, thêm BOM UTF-8. Cùng quy tắc với export vườn thiếu toạ độ.</summary>
internal static class CsvSafe
{
    /// <summary>Escape CSV (dấu phẩy, ngoặc kép, xuống dòng) và chặn CSV injection (= + - @, tab, CR đầu ô).</summary>
    public static string Cell(string? value)
    {
        var v = value ?? string.Empty;
        if (v.Length > 0 && (v[0] is '=' or '+' or '-' or '@' or '\t' or '\r'))
            v = "'" + v;
        if (v.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            v = "\"" + v.Replace("\"", "\"\"") + "\"";
        return v;
    }

    public static IRemoteStreamContent ToFile(StringBuilder sb, string fileName)
    {
        var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        var body = utf8Bom.GetBytes(sb.ToString());
        var bytes = new byte[3 + body.Length];
        utf8Bom.GetPreamble().CopyTo(bytes, 0);
        body.CopyTo(bytes, 3);
        return new RemoteStreamContent(new MemoryStream(bytes), fileName, "text/csv");
    }
}
