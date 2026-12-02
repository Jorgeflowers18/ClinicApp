import type { ManagedUser } from "@/modules/auth/types/user-admin.types"
import type { Professional } from "@/modules/appointments/types/appointment.types"
import type { StaffScope } from "@/modules/auth/types/auth.types"
/** Datos de la ficha del personal en la API (ADM-05). `scope`: toda la clínica o solo sus sedes (MC-03). */
export type StaffRecord = { firstName: string; lastName: string; documentType: string; documentNumber: string; phone: string; branchIds: string[]; scope: StaffScope }
/** Una persona del directorio. Con la API, `id` es el de su ficha y `staff` trae sus datos (ADM-05). */
export type ServerPerson = { id: string; name: string; user: ManagedUser | null; professional: Professional | null; staff?: StaffRecord }
/** Join by stable links; names/emails never decide whether two records are the same person. */
export function unifiedServerPeople(users: ManagedUser[], professionals: Professional[]): ServerPerson[] {
  const linked = new Set<string>()
  const people = users.map(user => {
    const professional = professionals.find(item => item.id === user.professionalId || item.userId === user.id) ?? null
    if (professional) linked.add(professional.id)
    return { id: user.id, name: user.name, user, professional }
  })
  return [...people, ...professionals.filter(item => !linked.has(item.id)).map(professional => ({ id: "professional:" + professional.id, name: professional.name, user: null, professional }))]
}
