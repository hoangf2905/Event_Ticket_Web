import * as z from "zod";

/** Khớp ràng buộc của backend (SubmitOrganizerApplicationRequest), FR10. */
export const organizerApplicationSchema = z.object({
  organizationName: z
    .string()
    .trim()
    .min(1, "Vui lòng nhập tên tổ chức.")
    .max(150, "Tên tổ chức không được vượt quá 150 ký tự."),
  contactEmail: z
    .string()
    .trim()
    .min(1, "Vui lòng nhập email liên hệ.")
    .email("Email không hợp lệ.")
    .max(256, "Email không được vượt quá 256 ký tự."),
  contactPhone: z
    .string()
    .trim()
    .regex(/^0\d{9,10}$/, "Số điện thoại gồm 10–11 chữ số, bắt đầu bằng 0."),
  description: z
    .string()
    .trim()
    .min(20, "Mô tả cần ít nhất 20 ký tự để Admin xét duyệt.")
    .max(2000, "Mô tả không được vượt quá 2000 ký tự."),
});

export type OrganizerApplicationFormValues = z.infer<typeof organizerApplicationSchema>;
