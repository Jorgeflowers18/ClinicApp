import type { AbsencesApi } from "./absences.contract"
import { httpAbsencesApi } from "./absences.http"

/** Vacaciones y permisos de los profesionales (ADM-06). Los hooks y las pantallas importan solo esto. */
export const absencesApi: AbsencesApi = httpAbsencesApi
