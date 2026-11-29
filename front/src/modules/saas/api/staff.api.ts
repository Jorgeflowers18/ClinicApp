import type { StaffApi } from "./staff.contract"
import { httpStaffApi } from "./staff.http"

/** Ficha del personal (ADM-05). Los hooks y las pantallas importan solo esto. */
export const staffApi: StaffApi = httpStaffApi
