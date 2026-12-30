namespace Arily.Enums;

/// <summary>P3-05: loại việc trong nhật ký canh tác.</summary>
public enum FarmingDiaryEventType
{
    BonPhan = 0,
    PhunThuoc = 1,
    TuoiNuoc = 2,
    CatTia = 3,
    ThuHoach = 4,
    SauBenh = 5,
    Khac = 6
}

/// <summary>P3-05: ai ghi nhật ký.</summary>
public enum FarmingDiarySource
{
    FarmerPortal = 0,
    Staff = 1
}

/// <summary>P3-05: loại tệp đính kèm.</summary>
public enum FarmingDiaryAttachmentKind
{
    Photo = 0,
    Voice = 1
}
