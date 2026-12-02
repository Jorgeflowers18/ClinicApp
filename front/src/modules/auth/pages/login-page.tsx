import { demoLandingPath } from "@/modules/saas/lib/demo-landing"
import { useRef } from "react"
import { zodResolver } from "@hookform/resolvers/zod"
import { Controller } from "react-hook-form"
import { useValidatedForm as useForm } from "@/shared/hooks/use-validated-form"
import { Link, Navigate, useLocation, useNavigate } from "react-router-dom"
import { ArrowRight, LoaderCircle, LockKeyhole, UserRound } from "lucide-react"

import { Button } from "@/components/ui/button"
import { Checkbox } from "@/components/ui/checkbox"
import { Input } from "@/components/ui/input"
import { PasswordInput } from "@/components/ui/password-input"
import { Field, FieldError, FieldGroup, FieldLabel } from "@/components/ui/field"
import { ApiError } from "@/shared/types/common"
import { getErrorMessage } from "@/shared/lib/error-message"

import { useLogin } from "../api/auth.queries"
import { AuthLayout, AuthNotice, AuthRememberHelp } from "../components/auth-layout"
import { SessionChecking } from "../components/session-checking"
import { useAuthStore } from "../store/auth-store"
import { loginSchema, type LoginFormValues } from "../types/auth.types"
import { useDemoContext,useSessionUser } from "@/modules/saas/state"

export function LoginPage() {
  const user = useSessionUser()
  const demoUserId=useDemoContext(state=>state.userId)
  const checking = useAuthStore((state) => state.status === "checking")
  const location = useLocation()
  const navigate = useNavigate()
  const demo = new URLSearchParams(location.search).get("demo")==="1"
  const login = useLogin(demo)
  const submitting = useRef(false)

  const {
    register,
    control,
    handleSubmit,
    formState: { errors },
  } = useForm<LoginFormValues>({
    resolver: zodResolver(loginSchema),
    defaultValues: { email: "", password: "", rememberMe: false },
  })
  const errorMessage = login.error instanceof ApiError && login.error.status >= 400 && login.error.status < 500
    ? getErrorMessage(login.error)
    : "No se pudo iniciar sesión. Inténtalo de nuevo."
  const passwordReset = (location.state as { passwordReset?: boolean } | null)?.passwordReset === true
  const selectionExpired = (location.state as { selectionExpired?: boolean } | null)?.selectionExpired === true

  // Al recargar con la API, primero se confirma si la cookie de renovación sigue valiendo.
  if (checking && !demo) return <SessionChecking />

  if (user && (!demo || demoUserId)) {
    const redirectTo = (location.state as { from?: string } | null)?.from ?? "/"
    const nextTarget = user.profile && user.profile.fullName.trim() ? demoUserId ? demoLandingPath() : redirectTo : "/perfil-usuario"
    return <Navigate to={nextTarget} replace />
  }

  function onSubmit(values: LoginFormValues) {
    if (submitting.current || login.isPending) return
    submitting.current = true
    login.mutate(values, {
      onSettled: () => { submitting.current = false },
      // MC-01: con varias clínicas, a elegir. El pase viaja en el estado del router, solo en memoria.
      onSuccess: (result) => {
        if (result?.kind !== "choose") return
        const from = (location.state as { from?: string } | null)?.from
        navigate("/elegir-clinica", { state: { selectionToken: result.selectionToken, institutions: result.institutions, from } })
      },
    })
  }

  return (
    <AuthLayout title="Iniciar sesión" description="Accede con tu usuario o correo para continuar." split>
      <form className="auth-form" noValidate onSubmit={(event) => { void handleSubmit(onSubmit)(event) }} aria-describedby="auth-description" aria-busy={login.isPending}>
        <FieldGroup>
          <Field data-invalid={!!errors.email}>
            <FieldLabel htmlFor="email">Usuario o correo electrónico</FieldLabel>
            <div className="auth-input-with-icon">
              <UserRound size={19} strokeWidth={1.6} aria-hidden="true" />
              <Input
                id="email"
                type="text"
                autoComplete="username"
                placeholder="nombre@clinica.com"
                required
                aria-invalid={!!errors.email}
                aria-describedby={errors.email ? "email-error" : undefined}
                {...register("email")}
              />
            </div>
            <FieldError id="email-error" errors={errors.email ? [errors.email] : undefined} />
          </Field>

          <Field data-invalid={!!errors.password}>
            <FieldLabel htmlFor="password">Contraseña</FieldLabel>
            <div className="auth-input-with-icon">
              <LockKeyhole size={19} strokeWidth={1.6} aria-hidden="true" />
              <PasswordInput
                id="password"
                autoComplete="current-password"
                placeholder="••••••••"
                required
                aria-invalid={!!errors.password}
                aria-describedby={errors.password ? "password-error" : undefined}
                {...register("password")}
              />
            </div>
            <FieldError id="password-error" errors={errors.password ? [errors.password] : undefined} />
          </Field>
        </FieldGroup>

        <div className="auth-options">
          <div className="auth-remember">
            <Controller control={control} name="rememberMe" render={({ field }) =>
              <Checkbox id="remember" checked={field.value} onCheckedChange={(checked) => field.onChange(checked === true)} aria-describedby="remember-status" />} />
            <FieldLabel htmlFor="remember">Recordarme</FieldLabel>
            <AuthRememberHelp />
          </div>
          <Link className="auth-link" to={`/recuperar-contrasena${demo?"?demo=1":""}`} state={location.state}>¿Olvidaste tu contraseña?</Link>
        </div>

        {passwordReset && !login.isError && (
          <AuthNotice>Contraseña actualizada. Inicia sesión con la nueva.</AuthNotice>
        )}

        {selectionExpired && !login.isError && (
          <AuthNotice error>El tiempo para elegir la clínica venció. Inicia sesión de nuevo.</AuthNotice>
        )}

        {login.isError && (
          <AuthNotice error>{errorMessage}</AuthNotice>
        )}

        <Button type="submit" className="auth-submit" disabled={login.isPending}>
          {login.isPending && <LoaderCircle className="size-4 animate-spin" aria-hidden="true" />}
          {login.isPending ? "Ingresando..." : "Iniciar sesión"}
          {!login.isPending && <ArrowRight className="auth-submit-arrow" size={18} aria-hidden="true" />}
        </Button>

        <p className="auth-navigation">
          ¿No tienes acceso?{" "}
          <Link className="auth-link" to={`/solicitar-acceso${demo?"?demo=1":""}`} state={location.state}>Solicitar acceso</Link>
        </p>
        {demo?<AuthNotice>Demostración frontend sin servidor. Usuarios: amorales, avega o ltorres. Clave pública: Demo12345!<br/><Link className="auth-link" to="/login">Usar autenticación real</Link></AuthNotice>:<p className="auth-navigation auth-demo-navigation"><Link className="auth-link" to="/login?demo=1">Explorar funciones SaaS en demostración</Link></p>}
      </form>
    </AuthLayout>
  )
}
