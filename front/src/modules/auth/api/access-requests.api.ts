import type { AccessRequestsApi } from "./access-requests.contract"
import { httpAccessRequestsApi } from "./access-requests.http"

/** Revisión de solicitudes de acceso (solo admin). Los hooks y las pantallas importan solo esto. */
export const accessRequestsApi: AccessRequestsApi = httpAccessRequestsApi
