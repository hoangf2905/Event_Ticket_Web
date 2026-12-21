import { api } from "./api";
import type { MyOrganizationResponse } from "../types";

/** Các tổ chức tôi là thành viên còn hoạt động. */
export function getMyOrganizations(): Promise<MyOrganizationResponse[]> {
  return api<MyOrganizationResponse[]>("/organizations/mine");
}
