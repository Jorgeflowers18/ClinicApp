import { useEffect, useId, useRef, useState, type ReactNode } from "react"
import { CalendarDays, ChartNoAxesCombined, CircleAlert, FolderClosed, Info, LockKeyhole, ShieldCheck } from "lucide-react"

import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader } from "@/components/ui/card"
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip"
import { HeaderThemeSwitch } from "@/app/layout/header-theme-switch"
import { usePublicInstitution } from "@/modules/institution/hooks/use-institution-profile"
import { BrandLogo } from "@/shared/components/brand-logo"
import { productBrand } from "@/shared/lib/product-brand"

import "../auth.css"

export function AuthLayout({ title, description, children, wide = false, split = false }: {
  title: string
  description: string
  children: ReactNode
  wide?: boolean
  split?: boolean
}) {
  const institution = usePublicInstitution()
  const heading = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    const previousTitle = document.title
    document.title = `${title} | ${productBrand.name}`
    return () => { document.title = previousTitle }
  }, [title])

  useEffect(() => { heading.current?.focus({ preventScroll: true }) }, [title])

  const AccessIcon = split ? ShieldCheck : LockKeyhole
  const footer = <p className="auth-footer"><AccessIcon size={split ? 16 : 14} aria-hidden="true" />Acceso para personal autorizado</p>
  const institutionIdentity = institution.name.trim() && <p className="auth-institution" data-auth-institution>
    {institution.logoImage && <img src={institution.logoImage} alt="Logo de la clínica" width={28} height={28} />}
    <span>Clínica: <strong>{institution.name}</strong></span>
  </p>

  return (
    <div className="auth-shell" data-auth-width={wide ? "wide" : "normal"} data-auth-layout={split ? "split" : "centered"}>
      <div className="auth-toolbar">
        <HeaderThemeSwitch />
      </div>

      <main className="auth-main" aria-labelledby="auth-title">
        {split && <><AuthBackdrop /><AuthProductPresentation /></>}
        <section className="auth-access" aria-labelledby="auth-title">
          <header className="auth-brand">
            <BrandLogo variant="horizontal" />
            <p className="auth-brand-tagline">{productBrand.tagline}</p>
          </header>

          <Card className="auth-card">
            <CardHeader className="auth-card-header">
              <h1 id="auth-title" ref={heading} tabIndex={-1}>{title}</h1>
              <p id="auth-description">{description}</p>
            </CardHeader>
            <CardContent className="auth-card-content">
              {children}
              {split && <>{footer}{institutionIdentity}</>}
            </CardContent>
          </Card>

          {!split && <>{institutionIdentity}{footer}</>}
        </section>
      </main>
    </div>
  )
}

function AuthProductPresentation() {
  const benefits = [
    { icon: CalendarDays, description: "Agenda y pacientes en un solo lugar" },
    { icon: FolderClosed, description: "Historial clínico y archivos organizados" },
    { icon: ChartNoAxesCombined, description: "Finanzas, reportes y mensajería integrados" },
  ]
  return <aside className="auth-presentation" aria-labelledby="valo-presentation-title">
    <div className="auth-presentation-content">
      <div className="auth-presentation-brand">
        <BrandLogo variant="stacked" />
        <p className="auth-tagline">{productBrand.tagline}</p>
      </div>
      <span className="auth-presentation-accent" aria-hidden="true" />
      <h2 id="valo-presentation-title">Gestiona tu clínica con claridad, orden y una experiencia moderna.</h2>
      <ul className="auth-benefits">{benefits.map(({ icon: Icon, description }) => <li key={description}>
        <span className="auth-benefit-icon"><Icon size={23} strokeWidth={1.8} aria-hidden="true" /></span>
        <p>{description}</p>
      </li>)}</ul>
    </div>
  </aside>
}

/** Decorative page curves; the original logo remains a separate, unmodified image. */
function AuthBackdrop() {
  const id = useId()
  return <svg className="auth-backdrop" viewBox="0 0 1200 800" preserveAspectRatio="none" aria-hidden="true" focusable="false">
    <defs>
      <linearGradient id={`${id}-sweep`} x1="0" y1="0" x2="1" y2="1">
        <stop offset="0" stopColor="var(--auth-wave-a)" />
        <stop offset=".55" stopColor="var(--auth-wave-b)" />
        <stop offset="1" stopColor="var(--auth-wave-c)" />
      </linearGradient>
      <linearGradient id={`${id}-ribbon`} x1="0" y1="1" x2="1" y2="0">
        <stop offset="0" stopColor="var(--auth-wave-c)" />
        <stop offset=".5" stopColor="var(--auth-wave-a)" />
        <stop offset="1" stopColor="var(--auth-wave-b)" />
      </linearGradient>
      <linearGradient id={`${id}-edge`} x1="0" y1="1" x2="1" y2="0">
        <stop offset="0" stopColor="var(--clinic-violet)" stopOpacity="0" />
        <stop offset=".45" stopColor="var(--linear-iris-violet)" />
        <stop offset=".7" stopColor="var(--linear-signal-teal)" />
        <stop offset="1" stopColor="var(--linear-signal-teal)" stopOpacity="0" />
      </linearGradient>
    </defs>
    <path d="M 760 -80 C 425 100 650 370 300 640 C 185 728 70 738 -80 792 L 1240 820 L 1240 -80 Z" fill={`url(#${id}-sweep)`} />
    <path className="auth-backdrop-glow" d="M 760 -80 C 425 100 650 370 300 640 C 185 728 70 738 -80 792" fill="none" stroke={`url(#${id}-edge)`} />
    <path className="auth-backdrop-edge" d="M 760 -80 C 425 100 650 370 300 640 C 185 728 70 738 -80 792" fill="none" stroke={`url(#${id}-edge)`} />
    <path d="M -80 760 C 180 550 260 900 550 620 C 810 374 820 560 1240 400 L 1240 820 L -80 820 Z" fill={`url(#${id}-ribbon)`} />
    <path className="auth-backdrop-glow" d="M -80 760 C 180 550 260 900 550 620 C 810 374 820 560 1240 400" fill="none" stroke={`url(#${id}-edge)`} />
    <path className="auth-backdrop-edge" d="M -80 760 C 180 550 260 900 550 620 C 810 374 820 560 1240 400" fill="none" stroke={`url(#${id}-edge)`} />
    <path d="M -80 770 C 220 640 420 850 680 600 C 880 410 1040 520 1280 380 L 1280 820 L -80 820 Z" fill={`url(#${id}-sweep)`} opacity=".6" />
  </svg>
}

export function AuthNotice({ children, error = false, id }: { children: ReactNode; error?: boolean; id?: string }) {
  const Icon = error ? CircleAlert : Info
  return <p id={id} className={"auth-notice" + (error ? " auth-notice-error" : "")} role={error ? "alert" : "note"}>
    <Icon size={16} aria-hidden="true" /><span>{children}</span>
  </p>
}

const rememberHelp = "Sin marcar, la sesión se cierra al cerrar el navegador. Márcalo solo en un equipo personal: la sesión durará 7 días."

export function AuthRememberHelp() {
  const [open, setOpen] = useState(false)
  return <>
    <Tooltip open={open} onOpenChange={setOpen}>
      <TooltipTrigger closeOnClick={false} onClick={() => setOpen(true)} render={
        <Button type="button" variant="ghost" size="icon" className="auth-help" aria-label="Información sobre Recordarme" aria-expanded={open} />
      }><Info size={14} aria-hidden="true" /></TooltipTrigger>
      <TooltipContent className="max-w-72">{rememberHelp}</TooltipContent>
    </Tooltip>
    <span id="remember-status" className="sr-only">{rememberHelp}</span>
  </>
}
