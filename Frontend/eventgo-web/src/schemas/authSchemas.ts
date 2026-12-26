import * as z from "zod";

export const emailSchema = z
  .string()
  .trim()
  .min(1, "Vui lòng nhập email.")
  .email("Email không hợp lệ.")
  .max(256, "Email không được vượt quá 256 ký tự.");

/** Quy tắc số điện thoại dùng chung FE & BE: bắt đầu bằng 0, gồm 10–11 chữ số. */
export const PHONE_REGEX = /^0\d{9,10}$/;
export const PHONE_ERROR_MESSAGE =
  "Số điện thoại gồm 10–11 chữ số, bắt đầu bằng 0.";

export const loginSchema = z.object({
  email: emailSchema,
  password: z
    .string()
    .min(1, "Vui lòng nhập mật khẩu.")
    .max(128, "Mật khẩu không được vượt quá 128 ký tự."),
});

export type LoginFormValues = z.infer<typeof loginSchema>;

export const PASSWORD_SPECIAL_CHAR_REGEX = /[^a-zA-Z0-9]/;

const strongPasswordSchema = z
  .string()
  .min(1, "Vui lòng nhập mật khẩu.")
  .min(8, "Mật khẩu phải có từ 8 đến 128 ký tự.")
  .max(128, "Mật khẩu phải có từ 8 đến 128 ký tự.")
  .refine((v) => /[a-z]/.test(v), "Mật khẩu phải chứa ít nhất 1 chữ cái thường.")
  .refine((v) => /[A-Z]/.test(v), "Mật khẩu phải chứa ít nhất 1 chữ cái hoa.")
  .refine((v) => /\d/.test(v), "Mật khẩu phải chứa ít nhất 1 chữ số.")
  .refine(
    (v) => PASSWORD_SPECIAL_CHAR_REGEX.test(v),
    "Mật khẩu phải chứa ít nhất 1 ký tự đặc biệt."
  );

export function getPasswordChecks(password: string, confirmPassword: string) {
  return {
    hasMinLength: password.length >= 8,
    hasUpperLower: /[a-z]/.test(password) && /[A-Z]/.test(password),
    hasNumber: /\d/.test(password),
    hasSpecial: PASSWORD_SPECIAL_CHAR_REGEX.test(password),
    isMatched: password !== "" && password === confirmPassword,
  };
}

export const registerSchema = z
  .object({
    fullName: z
      .string()
      .trim()
      .min(1, "Vui lòng nhập họ và tên.")
      .min(2, "Họ và tên phải có từ 2 đến 150 ký tự.")
      .max(150, "Họ và tên phải có từ 2 đến 150 ký tự."),
    email: emailSchema,
    password: strongPasswordSchema,
    confirmPassword: z.string().min(1, "Vui lòng xác nhận mật khẩu."),
    agreeTerms: z
      .boolean()
      .refine(
        (checked) => checked,
        "Bạn cần đồng ý với Điều khoản dịch vụ và Chính sách bảo mật."
      ),
  })
  .refine((data) => data.password === data.confirmPassword, {
    message: "Mật khẩu xác nhận không trùng khớp.",
    path: ["confirmPassword"],
  });

export type RegisterFormValues = z.infer<typeof registerSchema>;

export const updateProfileSchema = z.object({
  fullName: z
    .string()
    .trim()
    .min(1, "Vui lòng nhập họ và tên.")
    .min(2, "Họ và tên phải có từ 2 đến 150 ký tự.")
    .max(150, "Họ và tên phải có từ 2 đến 150 ký tự."),
  phoneNumber: z
    .string()
    .trim()
    .refine(
      (val) => val === "" || PHONE_REGEX.test(val),
      PHONE_ERROR_MESSAGE
    ),
});

export type UpdateProfileFormValues = z.infer<typeof updateProfileSchema>;

export const checkoutSchema = z.object({
  fullName: z
    .string()
    .trim()
    .min(1, "Vui lòng nhập họ và tên.")
    .min(2, "Họ và tên phải có từ 2 đến 150 ký tự.")
    .max(150, "Họ và tên phải có từ 2 đến 150 ký tự."),
  email: emailSchema,
  phone: z
    .string()
    .trim()
    .min(1, "Vui lòng nhập số điện thoại.")
    .regex(PHONE_REGEX, PHONE_ERROR_MESSAGE),
});

export type CheckoutFormValues = z.infer<typeof checkoutSchema>;

export const changePasswordSchema = z
  .object({
    currentPassword: z
      .string()
      .min(1, "Vui lòng nhập mật khẩu hiện tại.")
      .max(128, "Mật khẩu không được vượt quá 128 ký tự."),
    newPassword: strongPasswordSchema,
    confirmPassword: z.string().min(1, "Vui lòng xác nhận mật khẩu mới."),
  })
  .refine((data) => data.newPassword === data.confirmPassword, {
    message: "Mật khẩu xác nhận không trùng khớp.",
    path: ["confirmPassword"],
  });

export type ChangePasswordFormValues = z.infer<typeof changePasswordSchema>;

export const forgotPasswordSchema = z.object({
  email: emailSchema,
});

export type ForgotPasswordFormValues = z.infer<typeof forgotPasswordSchema>;

export const resetPasswordSchema = z
  .object({
    token: z
      .string()
      .trim()
      .min(1, "Thiếu mã đặt lại mật khẩu.")
      .max(128, "Mã đặt lại mật khẩu không hợp lệ."),
    newPassword: strongPasswordSchema,
    confirmPassword: z.string().min(1, "Vui lòng xác nhận mật khẩu mới."),
  })
  .refine((data) => data.newPassword === data.confirmPassword, {
    message: "Mật khẩu xác nhận không trùng khớp.",
    path: ["confirmPassword"],
  });

export type ResetPasswordFormValues = z.infer<typeof resetPasswordSchema>;
