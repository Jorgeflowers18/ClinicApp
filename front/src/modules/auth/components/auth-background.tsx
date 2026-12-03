import { useId } from "react"
import "./auth-background.css"

/** Shared decorative layer only; never positions or intercepts the access content. */
export function AuthBackground() {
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
