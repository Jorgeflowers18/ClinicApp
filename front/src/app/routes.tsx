import { Navigate, Route, Routes } from "react-router-dom"
import { lazy, Suspense } from "react"

import { ProtectedRoute } from "@/modules/auth/components/protected-route"
import { LoginPage } from "@/modules/auth/pages/login-page"
import { SelectInstitutionPage } from "@/modules/auth/pages/select-institution-page"
import { RecoverPasswordPage } from "@/modules/auth/pages/recover-password-page"
import { RequestAccessPage } from "@/modules/auth/pages/request-access-page"
import { ResetPasswordPage } from "@/modules/auth/pages/reset-password-page"
import { UserProfilePage } from "@/modules/auth/pages/user-profile-page"
import { PatientDetailPage } from "@/modules/patients/pages/patient-detail-page"
import { PatientFormPage } from "@/modules/patients/pages/patient-form-page"
import { PatientsListPage } from "@/modules/patients/pages/patients-list-page"
import { AppointmentsCalendarPage } from "@/modules/appointments/pages/appointments-calendar-page"
import { ClinicalHistoryListPage } from "@/modules/clinical-history/pages/clinical-history-list-page"
import {
  LegacyDentalHistoryRedirect,
  LegacyEntryRedirect,
  LegacyNewEntryRedirect,
} from "@/modules/clinical-history/pages/clinical-history-redirects"
import { TreatmentDetailPage } from "@/modules/treatments/pages/treatment-detail-page"
import { TreatmentFormPage } from "@/modules/treatments/pages/treatment-form-page"
import { TreatmentsListPage } from "@/modules/treatments/pages/treatments-list-page"
import { InventoryItemDetailPage } from "@/modules/inventory/pages/inventory-item-detail-page"
import { InventoryItemFormPage } from "@/modules/inventory/pages/inventory-item-form-page"
import { InventoryListPage } from "@/modules/inventory/pages/inventory-list-page"
import { InstitutionProfilePage } from "@/modules/institution/pages/institution-profile-page"
import { NotificationsReportPage } from "@/modules/notifications/pages/notifications-report-page"
import { FinancePage } from "@/modules/finance/pages/finance-page"
import { ReportsPage } from "@/modules/reports/pages/reports-page"
import { UnifiedAccessPage } from "@/modules/saas/pages/unified-access-page"
import { ActivationPage } from "@/modules/saas/pages/activation-page"

import { AppLayout } from "./layout/app-layout"
import { AdministrationPage } from "./pages/administration-page"
import { AccessRolesPage } from "@/modules/saas/pages/access-roles-page"
import { AccessRequestsPage } from "@/modules/saas/pages/access-requests-page"
import { DashboardPage } from "./pages/dashboard-page"
import { ForbiddenPage } from "./pages/forbidden-page"
import { NotFoundPage } from "./pages/not-found-page"

const PatientClinicalHistoryPage = lazy(() =>
  import("@/modules/clinical-history/pages/patient-clinical-history-page").then((module) => ({
    default: module.PatientClinicalHistoryPage,
  }))
)

const RegisterEncounterPage = lazy(() =>
  import("@/modules/clinical-history/pages/register-encounter-page").then((module) => ({
    default: module.RegisterEncounterPage,
  }))
)

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/elegir-clinica" element={<SelectInstitutionPage />} />
      <Route path="/recuperar-contrasena" element={<RecoverPasswordPage />} />
      <Route path="/solicitar-acceso" element={<RequestAccessPage />} />
      <Route path="/restablecer-contrasena" element={<ResetPasswordPage />} />
      <Route path="/403" element={<ForbiddenPage />} />

      <Route element={<ProtectedRoute />}>
        <Route element={<AppLayout />}>
          <Route path="/perfil-usuario" element={<UserProfilePage />} />
          <Route path="/activar-cuenta" element={<ActivationPage/>}/>
          <Route path="/cambio-inicial-contrasena" element={<ResetPasswordPage demoPurpose="first-login"/>}/>
          <Route path="/cambiar-contrasena" element={<ResetPasswordPage demoPurpose="profile"/>}/>
          <Route path="/" element={<DashboardPage />} />

          <Route path="/pacientes" element={<PatientsListPage />} />
          <Route path="/pacientes/nuevo" element={<PatientFormPage />} />
          <Route path="/pacientes/:id" element={<PatientDetailPage />} />
          <Route path="/pacientes/:id/editar" element={<PatientFormPage />} />

          <Route path="/citas" element={<AppointmentsCalendarPage />} />

          <Route path="/tratamientos" element={<TreatmentsListPage />} />
          <Route path="/tratamientos/nuevo" element={<TreatmentFormPage />} />
          <Route path="/tratamientos/:id" element={<TreatmentDetailPage />} />
          <Route path="/tratamientos/:id/editar" element={<TreatmentFormPage />} />

          <Route element={<ProtectedRoute allowedRoles={["admin", "medico"]} />}>
            <Route path="/historial-clinico" element={<ClinicalHistoryListPage />} />
            <Route
              path="/historial-clinico/paciente/:patientId"
              element={
                <Suspense fallback={<p>Cargando historia clínica…</p>}>
                  <PatientClinicalHistoryPage />
                </Suspense>
              }
            >
            <Route
              path="atencion/nueva"
              element={
                <Suspense fallback={<p>Cargando…</p>}>
                  <RegisterEncounterPage />
                </Suspense>
              }
            />
            </Route>
            <Route path="/historial-clinico/paciente/:patientId/odontologia" element={<LegacyDentalHistoryRedirect />} />
            <Route path="/historial-clinico/nuevo" element={<LegacyNewEntryRedirect />} />
            <Route path="/historial-clinico/:id" element={<LegacyEntryRedirect />} />
            <Route path="/historial-clinico/:id/editar" element={<LegacyEntryRedirect />} />
          </Route>

          <Route element={<ProtectedRoute allowedRoles={["admin", "recepcion"]} />}>
            <Route path="/inventario" element={<InventoryListPage />} />
            <Route path="/inventario/nuevo" element={<InventoryItemFormPage />} />
            <Route path="/inventario/:id" element={<InventoryItemDetailPage />} />
            <Route path="/inventario/:id/editar" element={<InventoryItemFormPage />} />

            <Route path="/notificaciones" element={<NotificationsReportPage />} />
            <Route path="/finanzas" element={<FinancePage />} />
          </Route>

          <Route element={<ProtectedRoute allowedRoles={["admin"]} />}>
            <Route path="/personal-accesos" element={<Navigate to="/accesos" replace />} />
            <Route path="/accesos" element={<UnifiedAccessPage />} />
            <Route path="/accesos/roles" element={<AccessRolesPage />} />
            <Route path="/accesos/solicitudes" element={<AccessRequestsPage />} />
            <Route path="/perfil-institucion" element={<InstitutionProfilePage />} />
            <Route path="/administracion/*" element={<AdministrationPage />} />
            <Route path="/reportes" element={<ReportsPage />} />
          </Route>
        </Route>
      </Route>

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  )
}
