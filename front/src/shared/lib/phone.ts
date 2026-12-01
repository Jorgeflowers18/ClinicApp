/**
 * El número de WhatsApp de un teléfono, en formato internacional, con la misma regla que el servidor
 * (`PhoneNumbers.ToWhatsApp`, MSG-03 W4):
 * - `09XXXXXXXX`, `9XXXXXXXX`, `+593 9…`, `593 9…` (y `+593 09…`) → `+5939XXXXXXXX`;
 * - `+<país>…` de otro país, con 8 a 15 dígitos → tal cual, sin separadores;
 * - los fijos (`02…` a `07…`) y todo lo demás → `null`: no es un celular.
 */
export function toWhatsAppNumber(phone: string | null | undefined): string | null {
  if (!phone?.trim()) return null
  const value = phone.trim().replace(/[\s\-().]/g, "")
  const international = value.startsWith("+")
  const digits = international ? value.slice(1) : value
  if (!/^\d+$/.test(digits)) return null

  if (digits.startsWith("593")) {
    let national = digits.slice(3)
    if (national.startsWith("0")) national = national.slice(1)
    return national.length === 9 && national.startsWith("9") ? `+593${national}` : null
  }
  if (international) return digits.length >= 8 && digits.length <= 15 ? `+${digits}` : null
  if (digits.length === 10 && digits.startsWith("09")) return `+593${digits.slice(1)}`
  if (digits.length === 9 && digits.startsWith("9")) return `+593${digits}`
  return null
}
