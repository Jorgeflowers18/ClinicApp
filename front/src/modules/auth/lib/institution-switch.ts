/**
 * Una clínica a la vez por navegador (MC-01, plan 13 § 3.4). La cookie de la sesión es una sola: si una pestaña cambia
 * de clínica, las demás quedan con un token de la anterior y, al renovarlo, recibirían la nueva sin darse cuenta.
 * Por eso la pestaña que cambia avisa a las otras por un `BroadcastChannel`, y la renovación revisa la clínica.
 */

export const sessionChannelName = "clinicapp-session"

export interface InstitutionChangedMessage {
  type: "institution-changed"
  institutionId: string
  name: string
}

/** ¿La sesión pasó a otra clínica? Sin clínica antes (o después) no cuenta como cambio. */
export function institutionChanged(previous: string | null | undefined, next: string | null | undefined): boolean {
  return Boolean(previous) && Boolean(next) && previous !== next
}

function channel(): BroadcastChannel | null {
  return typeof BroadcastChannel === "undefined" ? null : new BroadcastChannel(sessionChannelName)
}

/** Avisa a las demás pestañas que esta cambió de clínica. */
export function announceInstitutionChange(institutionId: string, name: string): void {
  const sender = channel()
  if (!sender) return
  sender.postMessage({ type: "institution-changed", institutionId, name } satisfies InstitutionChangedMessage)
  sender.close()
}

/** Escucha los cambios de clínica de otras pestañas. Devuelve la función para dejar de escuchar. */
export function onInstitutionChange(listener: (message: InstitutionChangedMessage) => void): () => void {
  const receiver = channel()
  if (!receiver) return () => {}
  receiver.onmessage = (event: MessageEvent<InstitutionChangedMessage>) => {
    if (event.data?.type === "institution-changed") listener(event.data)
  }
  return () => receiver.close()
}
