import { cn } from "@/lib/utils"
import { institutionInitials } from "@/modules/institution/lib/institution-initials"
import { productBrand } from "@/shared/lib/product-brand"

import styles from "./brand-logo.module.css"

/** Original VALO assets; CSS follows the existing root theme without recoloring images. */
export function BrandLogo({ className, variant = "symbol" }: { className?: string; variant?: "symbol" | "horizontal" | "stacked" }) {
  const dimensions = variant === "horizontal" ? { width: 2268, height: 518 } : variant === "stacked" ? { width: 1582, height: 1626 } : { width: 1390, height: 1048 }
  const file = variant === "horizontal" ? "valo-horizontal" : "valo-logo"
  return (
    <span data-slot="brand-logo" data-variant={variant} className={cn(styles.product, className)} role="img" aria-label={`${productBrand.name} — ${productBrand.subtitle}`}>
      {variant === "symbol"
        ? <img src="/brand/valo-simbolo.png" {...dimensions} alt="" aria-hidden="true" className={styles.productImage} decoding="async" />
        : <>{(["claro", "oscuro"] as const).map(theme => <img key={theme} src={`/brand/${file}-${theme}.png`} {...dimensions} alt="" aria-hidden="true" data-logo-theme={theme} className={styles.productImage} decoding="async" />)}</>}
    </span>
  )
}

/** All institutional initials share the same generator as the Sidebar and preview. */
export function InstitutionLogo({ image, name, className, imageClassName }: {
  image: string | null
  name: string
  className?: string
  imageClassName?: string
}) {
  if (image) {
    return <img src={image} alt="Logo de la clínica" className={imageClassName ?? className} />
  }
  const text = institutionInitials(name)
  return <span className={cn("clinic-institution-mark", styles.institutionMark, className)} aria-hidden="true">{text}</span>
}
