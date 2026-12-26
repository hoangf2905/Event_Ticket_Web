import * as z from "zod";
import { emailSchema, PHONE_ERROR_MESSAGE, PHONE_REGEX } from "./authSchemas";

/** Khớp ràng buộc của backend (SubmitOrganizerApplicationRequest), FR10. */
export const organizerApplicationSchema = z.object({
  organizationName: z
    .string()
    .trim()
    .min(1, "Vui lòng nhập tên tổ chức.")
    .max(150, "Tên tổ chức không được vượt quá 150 ký tự."),
  contactEmail: emailSchema,
  contactPhone: z
    .string()
    .trim()
    .min(1, "Vui lòng nhập số điện thoại.")
    .regex(PHONE_REGEX, PHONE_ERROR_MESSAGE),
  description: z
    .string()
    .trim()
    .min(1, "Vui lòng nhập mô tả tổ chức.")
    .max(2000, "Mô tả không được vượt quá 2000 ký tự."),
});

export type OrganizerApplicationFormValues = z.infer<typeof organizerApplicationSchema>;
