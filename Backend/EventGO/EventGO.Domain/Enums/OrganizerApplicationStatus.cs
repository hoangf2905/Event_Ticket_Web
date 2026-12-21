namespace EventGO.Domain.Enums;

public enum OrganizerApplicationStatus
{
    Pending = 0,  // Chờ duyệt
    Approved = 1, // Đã duyệt, người nộp có vai Ban tổ chức
    Rejected = 2  // Bị từ chối, kèm lý do
}
