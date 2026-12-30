using System;
using System.Text;
using Arily.Enums;

namespace Arily.Collection;

/// <summary>Kiểm tra tệp theo nội dung (magic bytes), không tin Content-Type hay đuôi tệp do client gửi.</summary>
public static class FarmingDiaryFileInspector
{
    public const long MaxPhotoBytes = 5L * 1024 * 1024;
    public const long MaxVoiceBytes = 3L * 1024 * 1024;
    public const int MaxPhotosPerEntry = 3;
    public const int MaxVoicePerEntry = 1;

    /// <summary>Số byte đầu cần đọc để nhận dạng.</summary>
    public const int HeaderLength = 16;

    public static long MaxBytes(FarmingDiaryAttachmentKind kind)
        => kind == FarmingDiaryAttachmentKind.Photo ? MaxPhotoBytes : MaxVoiceBytes;

    /// <summary>Trả Content-Type chuẩn nếu nội dung đúng là ảnh/ghi âm được phép, ngược lại null.</summary>
    public static string? Detect(FarmingDiaryAttachmentKind kind, ReadOnlySpan<byte> h)
        => kind == FarmingDiaryAttachmentKind.Photo ? DetectPhoto(h) : DetectVoice(h);

    private static string? DetectPhoto(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF)
            return "image/jpeg";
        if (h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47
            && h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A)
            return "image/png";
        if (h.Length >= 12 && Ascii(h, 0, "RIFF") && Ascii(h, 8, "WEBP"))
            return "image/webp";
        return null;
    }

    private static string? DetectVoice(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 8 && Ascii(h, 4, "ftyp"))
            return "audio/mp4";
        if (h.Length >= 4 && Ascii(h, 0, "OggS"))
            return "audio/ogg";
        if (h.Length >= 4 && h[0] == 0x1A && h[1] == 0x45 && h[2] == 0xDF && h[3] == 0xA3)
            return "audio/webm";
        if (h.Length >= 3 && Ascii(h, 0, "ID3"))
            return "audio/mpeg";
        if (h.Length >= 2 && h[0] == 0xFF)
        {
            // ADTS AAC: FFF1/FFF9 (layer 00). MP3: FFEx/FFFx với layer khác 00.
            if (h[1] == 0xF1 || h[1] == 0xF9)
                return "audio/aac";
            if ((h[1] & 0xE0) == 0xE0 && (h[1] & 0x06) != 0)
                return "audio/mpeg";
        }
        return null;
    }

    private static bool Ascii(ReadOnlySpan<byte> h, int offset, string text)
    {
        if (h.Length < offset + text.Length)
            return false;
        for (var i = 0; i < text.Length; i++)
        {
            if (h[offset + i] != (byte)text[i])
                return false;
        }
        return true;
    }
}
