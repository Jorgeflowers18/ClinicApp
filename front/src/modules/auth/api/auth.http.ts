import type { components } from "@/shared/api/schema"
import { apiPost, apiPut } from "@/shared/lib/http"
import { ApiError } from "@/shared/types/common"

import type { AuthApi } from "./auth.contract"
import { avatarLimits, fitImage } from "@/shared/lib/fit-image"
import { roles, type AuthUser, type InstitutionChoice, type LoginResponse, type LoginResult, type Role } from "../types/auth.types"

type AuthUserDto = components["schemas"]["AuthUserDto"]
type LoginResponseDto = components["schemas"]["LoginResponse"]
type LoginResultDto = components["schemas"]["LoginResult"]
type InstitutionChoiceDto = components["schemas"]["InstitutionChoiceDto"]

function toRole(role: string): Role {
  if ((roles as readonly string[]).includes(role)) return role as Role
  throw new ApiError("Tu cuenta tiene un rol que esta versión de la aplicación no reconoce.", 403)
}

export const toAuthUser = (dto: AuthUserDto): AuthUser => ({
  id: dto.id,
  name: dto.name,
  email: dto.email,
  username: dto.username ?? null,
  role: toRole(dto.role),
  professionalId: dto.professionalId,
  profile: dto.profile && { ...dto.profile, avatarImage: dto.profile.avatarImage ?? null },
  modules: dto.modules ?? [],
  firstName: dto.firstName ?? "",
  lastName: dto.lastName ?? "",
  phone: dto.phone ?? "",
  institution: dto.institution ? { ...dto.institution, logoImage: dto.institution.logoImage ?? null } : null,
  institutions: (dto.institutions ?? []).map(toInstitutionChoice),
  scope: dto.scope === "sedes" ? "sedes" : "clinica",
  branchIds: dto.branchIds ?? [],
})

const toInstitutionChoice = (dto: InstitutionChoiceDto): InstitutionChoice => ({
  id: dto.id,
  name: dto.name,
  logoText: dto.logoText,
  logoImage: dto.logoImage ?? null,
  role: toRole(dto.role),
  lastSelected: dto.lastSelected,
})

const toLoginResult = (dto: LoginResultDto): LoginResult =>
  dto.requiresInstitution && dto.selectionToken
    ? { kind: "choose", selectionToken: dto.selectionToken, institutions: (dto.institutions ?? []).map(toInstitutionChoice) }
    : { kind: "session", session: { accessToken: dto.accessToken ?? "", expiresIn: dto.expiresIn ?? 0, user: toAuthUser(dto.user!) } }

const toLoginResponse = (dto: LoginResponseDto): LoginResponse => ({
  accessToken: dto.accessToken,
  expiresIn: dto.expiresIn,
  user: toAuthUser(dto.user),
})

export const httpAuthApi: AuthApi = {
  async login({ email: identifier, password, rememberMe }) {
    return toLoginResult(await apiPost<LoginResultDto>("/auth/login", { identifier: identifier.trim(), password, rememberMe }))
  },
  async selectInstitution(institutionId, selectionToken) {
    return toLoginResponse(await apiPost<LoginResponseDto>("/auth/select-institution", { institutionId, selectionToken }))
  },
  async refresh() {
    try {
      return toLoginResponse(await apiPost<LoginResponseDto>("/auth/refresh"))
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) return null
      throw error
    }
  },
  async logout() {
    await apiPost("/auth/logout")
  },
  async updateProfile(profile) {
    const avatarImage = await fitImage(profile.avatarImage, avatarLimits)
    return toAuthUser(await apiPut<AuthUserDto>("/auth/me/profile", { ...profile, avatarImage }))
  },
  async updateIdentity({ firstName, lastName, phone }) {
    return toAuthUser(await apiPut<AuthUserDto>("/auth/me/identity", { firstName: firstName.trim(), lastName: lastName.trim(), phone: phone.trim() }))
  },
  async updateUsername(username) {
    return toAuthUser(await apiPut<AuthUserDto>("/auth/me/username", { username: username.trim() }))
  },
  async requestPasswordRecovery(identifier) {
    await apiPost("/auth/password-recovery", { identifier: identifier.trim() })
  },
  async resetPassword(token, password) {
    await apiPost("/auth/password-reset", { token, password })
  },
  async requestAccess(values) {
    await apiPost("/auth/access-requests", values)
  },
}
