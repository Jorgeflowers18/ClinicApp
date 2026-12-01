import { useEffect } from "react"
import { useTheme } from "next-themes"
import { productBrand } from "@/shared/lib/product-brand"

/** A single favicon and touch icon follow next-themes; no second theme store. */
export function ProductMetadata() {
  const { resolvedTheme } = useTheme()
  useEffect(() => { document.title = productBrand.title }, [])
  useEffect(() => {
    const theme = resolvedTheme === "dark" || !resolvedTheme && document.documentElement.classList.contains("dark") ? "oscuro" : "claro"
    const icon = document.querySelector<HTMLLinkElement>("#valo-favicon")
    if (icon) { icon.href = `/brand/favicon-${theme}-32.png`; icon.type = "image/png"; icon.sizes.value = "32x32" }
    const touch = document.querySelector<HTMLLinkElement>("#valo-touch-icon")
    if (touch) touch.href = `/brand/apple-touch-icon-${theme}.png`
    const color = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]')
    if (color) color.content = getComputedStyle(document.documentElement).getPropertyValue("--background").trim()
  }, [resolvedTheme])
  return null
}
