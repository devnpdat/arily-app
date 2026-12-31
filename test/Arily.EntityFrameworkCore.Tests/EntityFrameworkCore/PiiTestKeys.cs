using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Arily.Privacy;

namespace Arily.EntityFrameworkCore;

/// <summary>
/// Khoá PII "đã nghỉ" chỉ dùng trong test EF (sinh ngẫu nhiên mỗi tiến trình), để giả lập dữ liệu mã hoá bằng khoá cũ
/// trước khi xoay khoá. Ring của module test = khoá tạm hiện tại (k1) + khoá này ở <see cref="PiiKeyRingFactory.RetiredKeysVar"/>.
/// Kid có '_' để kiểm tra điều kiện SQL không coi '_' là ký tự đại diện.
/// </summary>
public static class PiiTestKeys
{
    public const string RetiredKeyId = "k_0";

    public static readonly byte[] RetiredKey = RandomNumberGenerator.GetBytes(PiiKeyRing.KeySize);

    public static string RetiredKeysValue => RetiredKeyId + ":" + Convert.ToBase64String(RetiredKey);

    /// <summary>Protector chỉ có khoá cũ: Protect() cho ra bản mã <c>enc:v1:k_0:</c> như dữ liệu trước khi xoay khoá.</summary>
    public static PiiProtector CreateRetiredProtector() =>
        new(new PiiKeyRing(
            RetiredKeyId,
            new Dictionary<string, byte[]> { [RetiredKeyId] = RetiredKey },
            RandomNumberGenerator.GetBytes(PiiKeyRing.KeySize)));
}
