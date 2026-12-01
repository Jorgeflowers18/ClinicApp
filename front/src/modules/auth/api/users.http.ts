import type { components } from "@/shared/api/schema"
import { apiGet, apiPost, apiPut } from "@/shared/lib/http"

import type { UsersApi } from "./users.contract"
import { accountStatuses, type AccountStatus, type ManagedUser, type UserFormValues } from "../types/user-admin.types"

type UserDto = components["schemas"]["UserDto"]
type UserCreatedDto = components["schemas"]["UserCreatedDto"]
type UserUpdateRequest = components["schemas"]["UserUpdateRequest"]
type PasswordLinkDto = components["schemas"]["PasswordLinkDto"]
type UsernameAvailabilityDto = components["schemas"]["UsernameAvailabilityDto"]

const toStatus = (dto: UserDto): AccountStatus =>
  (accountStatuses as readonly string[]).includes(dto.status) ? dto.status as AccountStatus : dto.active ? "active" : "inactive"

export const toUser = (dto: UserDto): ManagedUser => ({
  ...dto,
  role: dto.role as ManagedUser["role"],
  username: dto.username ?? null,
  status: toStatus(dto),
  passwordSetAt: dto.passwordSetAt ?? null,
  accessRoleIds: dto.accessRoleIds ?? [],
})

const toRequest = (values: UserFormValues): UserUpdateRequest => ({
  name: values.name.trim(),
  email: values.email.trim(),
  role: values.role,
  professionalId: values.professionalId || null,
  active: values.active,
  // Sin `username` la API lo conserva (undefined no viaja en el JSON); "" lo quita.
  ...(values.username !== undefined ? { username: values.username.trim() } : {}),
  // `pending` no se guarda: la cuenta sigue activa y pendiente hasta que use su enlace.
  ...(values.status !== undefined ? { status: values.status === "pending" ? "active" : values.status } : {}),
  ...(values.accessRoleIds !== undefined ? { accessRoleIds: values.accessRoleIds } : {}),
})

export const httpUsersApi: UsersApi = {
  async list(signal) {
    return (await apiGet<UserDto[]>("/users", { signal })).map(toUser)
  },
  async create(values) {
    // Una cuenta nueva siempre empieza activa (pendiente): `active` y `status` no se envían.
    const { active: _active, status: _status, ...body } = toRequest(values)
    const extra = {
      ...(values.accessRequestId ? { accessRequestId: values.accessRequestId } : {}),
      ...(values.firstName?.trim() ? { firstName: values.firstName.trim(), lastName: values.lastName?.trim() ?? "" } : {}),
      ...(values.sendEmail ? { sendEmail: true } : {}),
    }
    const dto = await apiPost<UserCreatedDto>("/users", { ...body, ...extra })
    return { user: toUser(dto.user), passwordLink: dto.passwordLink }
  },
  async update(id, values) {
    return toUser(await apiPut<UserDto>(`/users/${id}`, toRequest(values)))
  },
  async createPasswordLink(id, options) {
    const body = { ...(options?.revokeSessions ? { revokeSessions: true } : {}), ...(options?.sendEmail ? { sendEmail: true } : {}) }
    return apiPost<PasswordLinkDto>(`/users/${id}/password-link`, Object.keys(body).length ? body : undefined)
  },
  async usernameAvailability(username, excludeUserId, signal) {
    const query = new URLSearchParams({ username: username.trim() })
    if (excludeUserId) query.set("excludeUserId", excludeUserId)
    const dto = await apiGet<UsernameAvailabilityDto>(`/users/username-availability?${query}`, { signal })
    return { available: dto.available, message: dto.message ?? null }
  },
}
