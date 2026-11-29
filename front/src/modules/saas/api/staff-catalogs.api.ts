import type { StaffCatalogsApi } from "./staff-catalogs.contract"
import { httpStaffCatalogsApi } from "./staff-catalogs.http"

/** Tipos de profesionales y especialidades (ADM-04). Los hooks y las pantallas importan solo esto. */
export const staffCatalogsApi: StaffCatalogsApi = httpStaffCatalogsApi
