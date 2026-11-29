import type { Professional } from "@/modules/appointments/types/appointment.types"
import { useDemoContext,useSaasData } from "../state"
import { useStaffInstitution } from "./institution-scope"
import { normalizedCatalogName } from "./specialty-policy"
import type { ProfessionalType,SaasData,Specialty } from "../types"
import { useProfessionalTypes,useSpecialties } from "../api/staff-catalogs.queries"
/** Existing API specialty labels are projected into the same catalog, never guessed from a professional type. */
export function professionalSpecialtyCatalog(data:SaasData,scope:string,professionals:Professional[]):Specialty[]{
 const result=data.specialties.filter(item=>item.organizationId===scope)
 for(const person of professionals){
  const metadata=data.serverStaffSettings?.[scope]?.[person.userId??""]??data.serverStaffSettings?.[scope]?.["professional:"+person.id]
  if(metadata?.specialtyIds?.length)continue
  if(!person.specialty.trim()||result.some(item=>item.id==="legacy-specialty:"+encodeURIComponent(normalizedCatalogName(person.specialty))||normalizedCatalogName(item.name)===normalizedCatalogName(person.specialty)))continue
  result.push({id:"legacy-specialty:"+encodeURIComponent(normalizedCatalogName(person.specialty)),organizationId:scope,name:person.specialty,description:"Especialidad existente en la API; pendiente de clasificar.",active:true})
 }
 return result
}
/** Con la API (ADM-04) el catálogo sale de `GET /specialties`; en la demostración, del navegador. */
export function useSpecialtyCatalog():(Specialty&{professionalCount?:number})[]{
 const data=useSaasData(),demo=useDemoContext(state=>state.userId),{organizationId}=useStaffInstitution(),server=useSpecialties({enabled:!demo})
 // La demostración no tiene profesionales de la API: su catálogo es el del navegador.
 return demo?professionalSpecialtyCatalog(data,organizationId,[]):server.data??[]
}
/** Tipos de profesionales: con la API, `GET /professional-types`; en la demostración, los del navegador. */
export function useProfessionalTypeCatalog():(ProfessionalType&{professionalCount?:number})[]{
 const data=useSaasData(),demo=useDemoContext(state=>state.userId),{organizationId}=useStaffInstitution(),server=useProfessionalTypes({enabled:!demo})
 return demo?(data.professionalTypes??[]).filter(item=>item.organizationId===organizationId):server.data??[]
}
/** Especialidades del profesional: con la API, las de `specialtyIds`; si no, lo guardado o el texto de antes. */
export function professionalSpecialtyIds(professional:Professional|undefined|null,catalog:Specialty[],saved?:string[]){
 if(professional?.specialtyIds?.length)return professional.specialtyIds
 return saved??(professional?catalog.filter(item=>item.id==="legacy-specialty:"+encodeURIComponent(normalizedCatalogName(professional.specialty))||normalizedCatalogName(item.name)===normalizedCatalogName(professional.specialty)).map(item=>item.id):[])
}
