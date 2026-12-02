import { useRef,useState } from "react"
import { z } from "zod"
import { zodResolver } from "@hookform/resolvers/zod"
import { ChevronDown } from "lucide-react"
import { toast } from "sonner"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Checkbox } from "@/components/ui/checkbox"
import { Field,FieldLabel,FieldError } from "@/components/ui/field"
import { Dialog,DialogContent,DialogHeader,DialogTitle,DialogDescription,DialogBody,DialogFooter } from "@/components/ui/dialog"
import { useValidatedForm } from "@/shared/hooks/use-validated-form"
import { useModalAccordion } from "@/shared/hooks/use-modal-accordion"
import { documentValidationMessage } from "@/shared/lib/ecuadorian-cedula"
import { getErrorMessage } from "@/shared/lib/error-message"
import { applyServerFieldErrors } from "@/shared/lib/field-issues"
import { useUsers } from "@/modules/auth/api/users.queries"
import { useSaveStaff,useStaff } from "../api/staff.queries"
import { absencesApi } from "../api/absences.api"
import { invalidateAbsences } from "../api/absences.queries"
import type { ServerPerson } from "../lib/server-people"
import type { Professional } from "@/modules/appointments/types/appointment.types"
import type { ManagedUser } from "@/modules/auth/types/user-admin.types"
import { readDemoData } from "../adapters/demo-repository"
import { useSaasData } from "../state"
import { useStaffInstitution } from "../lib/institution-scope"
import { useSpecialtyCatalog,useProfessionalTypeCatalog,professionalSpecialtyIds } from "../lib/specialty-catalog"
import { specialtySelectionError } from "../lib/specialty-policy"
import { initialPersonNames } from "../lib/server-person-settings"
import { builtinRoleId } from "../lib/access-catalogs"
import { clinicDay } from "../lib/professional-policy"
import { professionalStates,type StaffSettings,type ProfessionalState } from "../types"
import { canLimitScope,staffScopeClosesSessions,staffScopeIssue,staffScopeLabels,type StaffScope } from "../lib/staff-scope"
import { SaasSelect } from "./controls"
import { SpecialtySelection } from "./specialty-selection"
const schema=z.object({firstName:z.string().trim().min(1,"Ingresa los nombres."),lastName:z.string().trim().min(1,"Ingresa los apellidos."),documentType:z.string(),documentNumber:z.string(),phone:z.string().trim().refine(value=>!value||/^\+?[\d ()-]{7,20}$/.test(value),"Ingresa un teléfono válido."),professionalTypeId:z.string(),specialtyIds:z.array(z.string()),registration:z.string().max(40,"Hasta 40 caracteres."),siteIds:z.array(z.string()),scope:z.enum(["clinica","sedes"]),state:z.enum(["ACTIVE","INACTIVE","VACATION","LEAVE","RETIRED"]),from:z.string(),to:z.string()}).superRefine((value,ctx)=>{
 const issue=documentValidationMessage(value.documentType,value.documentNumber);if(issue)ctx.addIssue({code:"custom",path:["documentNumber"],message:issue})
 if(["VACATION","LEAVE"].includes(value.state)&&(!/^\d{4}-\d{2}-\d{2}$/.test(value.from)||!value.to||value.to<value.from))ctx.addIssue({code:"custom",path:["from"],message:"Indica un período válido de inicio y finalización."})
})
type Values=z.infer<typeof schema>
type Props={person?:ServerPerson|null;user?:ManagedUser|null;professional?:Professional|null;createProfessional?:boolean;onClose:()=>void}
export function ServerProfileDialog(props:Props){
 // Si llega un profesional o una cuenta sin su ficha (por ejemplo, desde Administración), se busca en el directorio:
 // así se edita su persona y no se registra otra (ADM-05).
 const lookup=!props.person&&Boolean(props.professional||props.user),staff=useStaff({enabled:lookup})
 if(lookup&&staff.isPending)return null
 const person=props.person??(lookup?staff.data?.find(item=>(props.professional&&item.professional?.id===props.professional.id)||(props.user&&item.user?.id===props.user.id)):undefined)
 return <ServerProfileForm key={person?.id??props.user?.id??props.professional?.id??"new"} {...props} person={person}/>
}
function ServerProfileForm({person,user:providedUser,professional,createProfessional=false,onClose}:Props){
 const data=useSaasData(),{organizationId,organization,profile}=useStaffInstitution(),users=useUsers(),user=providedUser??users.data?.find(item=>item.id===professional?.userId),clinical=Boolean(professional)||createProfessional
 const catalog=useSpecialtyCatalog(),types=useProfessionalTypeCatalog(),scopeSettings=data.serverStaffSettings?.[organizationId]??{},settingsId=user?.id??"professional:"+professional?.id
 const [original]=useState<StaffSettings>(()=>({...readDemoData().serverStaffSettings?.[organizationId]?.["professional:"+professional?.id],...readDemoData().serverStaffSettings?.[organizationId]?.[settingsId],accessRoleIds:scopeSettings[settingsId]?.accessRoleIds??(user?[builtinRoleId(organizationId,user.role)]:[]),professionalTypeId:professional?.professionalTypeId??(scopeSettings[settingsId]??scopeSettings["professional:"+professional?.id])?.professionalTypeId??null}))
 // ADM-05: nombres, documento, teléfono y sedes vienen de la ficha de la API.
 const staff=person?.staff,names=staff?{firstName:staff.firstName,lastName:staff.lastName}:initialPersonNames(user?.name??professional?.name??"",original),oldIds=professionalSpecialtyIds(professional,catalog,original.specialtyIds)
 // ADM-06: el estado y el periodo de hoy vienen de la API.
 const state=clinical&&professional?professional.effectiveStatus:"ACTIVE",absence=professional?.currentAbsence??null
 const root=useRef<HTMLDivElement>(null),savedId=useRef<string|undefined>(undefined),saveStaff=useSaveStaff(),[failure,setFailure]=useState("")
 const accordion=useModalAccordion(root,"personal")
 // MC-03: el alcance es de quien tiene cuenta, y el administrador siempre ve toda la clínica.
 const limitable=Boolean(user)&&canLimitScope(user?.role),currentScope:StaffScope=staff?.scope??"clinica"
 const form=useValidatedForm<Values>({resolver:zodResolver(schema),defaultValues:{...names,documentType:staff?.documentType??original.documentType??"otro",documentNumber:staff?.documentNumber??original.documentNumber??"",phone:staff?.phone??original.phone??"",professionalTypeId:original.professionalTypeId??"",specialtyIds:oldIds,registration:professional?.registrationNumber??"",siteIds:staff?.branchIds??original.siteIds??[],scope:currentScope,state:state as ProfessionalState,from:absence?.from??clinicDay(),to:absence?.to??""}},root)
 const values=form.watch(),errors=form.formState.errors
 const groups=[{id:"personal",title:"Datos personales",fields:["firstName","lastName","documentNumber","phone"]},...(clinical?[{id:"professional",title:"Perfil profesional",fields:["professionalTypeId","specialtyIds","registration","state","from","to"]}]:[]),{id:"sites",title:"Sedes y alcance",fields:["scope","siteIds"]}]
 function reveal(field:string){const group=groups.find(item=>item.fields.includes(field));if(group)accordion.request(group.id,'[name="'+field+'"],[data-validation-field="'+field+'"]')}
 async function save(next:Values){
 setFailure("")
 try{
  if(clinical){
   const issue=specialtySelectionError(catalog,next.specialtyIds,next.professionalTypeId||null,oldIds,original.professionalTypeId)
   if(issue){form.setError("specialtyIds",{message:issue});reveal("specialtyIds");return}
   if(!next.specialtyIds.length){form.setError("specialtyIds",{message:"Selecciona al menos una especialidad."});reveal("specialtyIds");return}
  }
  const scopeIssue=limitable?staffScopeIssue(next.scope,next.siteIds,user?.role):null
  if(scopeIssue){form.setError("siteIds",{message:scopeIssue});reveal("siteIds");return}
  if(next.state==="RETIRED"&&state!=="RETIRED"&&!confirm("¿Confirmas el retiro del profesional? Se conservarán sus registros y citas históricas."))return
  // ADM-05: una sola operación guarda la ficha, el perfil profesional (ids de ADM-04) y el nombre de la cuenta.
  const result=await saveStaff.mutateAsync({id:person?.id??savedId.current,input:{firstName:next.firstName,lastName:next.lastName,documentType:next.documentType,documentNumber:next.documentNumber,phone:next.phone,branchIds:next.siteIds,scope:limitable?next.scope:undefined,
   professional:clinical?{registrationNumber:next.registration,professionalTypeId:next.professionalTypeId||null,specialtyIds:next.specialtyIds,status:next.state==="INACTIVE"||next.state==="RETIRED"?next.state:"ACTIVE"}:undefined}})
  savedId.current=result.person.id
  // MC-03 D11: con otro alcance (o con otras sedes si ve solo las suyas), la API cierra sus sesiones en esta clínica.
  if(person&&user&&staffScopeClosesSessions({scope:currentScope,branchIds:staff?.branchIds??[]},{scope:limitable?next.scope:currentScope,branchIds:next.siteIds}))toast.info(`Se cerraron las sesiones de ${result.person.name} en esta clínica. Verá sus sedes nuevas cuando vuelva a iniciar sesión.`)
  const savedProfessional=result.person.professional
  if(result.futureAppointments>0)toast.warning("El profesional tiene citas futuras. Revísalas en Citas; no se han cancelado.")
  // ADM-06: vacaciones y permisos son periodos en la API. Volver a "Activo" borra el periodo de hoy.
  if(clinical&&savedProfessional){
   if(next.state==="VACATION"||next.state==="LEAVE"){
    const input={type:next.state,from:next.from,to:next.to}
    const saved=absence?await absencesApi.update(savedProfessional.id,absence.id,input):await absencesApi.create(savedProfessional.id,input)
    if(saved.conflictingAppointments>0)toast.warning(`Hay ${saved.conflictingAppointments} cita(s) dentro del periodo. Revísalas en Citas: no se han cancelado.`)
   }else if(absence)await absencesApi.remove(savedProfessional.id,absence.id)
   invalidateAbsences()
  }
  onClose()
 }catch(error){if(!applyServerFieldErrors(form,error).length)setFailure(getErrorMessage(error))}
 }
 const text=(key:"firstName"|"lastName"|"documentNumber"|"phone"|"registration"|"from"|"to",label:string,type="text")=><Field data-invalid={Boolean(errors[key])}><FieldLabel htmlFor={"profile-"+key}>{label}</FieldLabel><Input id={"profile-"+key} type={type} {...form.register(key,key==="documentNumber"?{onBlur:()=>void form.trigger("documentNumber")}:undefined)} aria-invalid={Boolean(errors[key])}/><FieldError>{errors[key]?.message}</FieldError></Field>
 const contents={
 personal:<div className="saas-grid">{text("firstName","Nombres *")}{text("lastName","Apellidos *")}<SaasSelect label="Tipo de documento" value={values.documentType} items={{cedula:"Cédula ecuatoriana",pasaporte:"Pasaporte",extranjero:"Documento extranjero",ruc:"RUC",otro:"Otro documento"}} onChange={value=>form.setValue("documentType",value,{shouldDirty:true,shouldValidate:Boolean(errors.documentNumber)})}/>{text("documentNumber","Número de documento")}{text("phone","Teléfono","tel")}</div>,
 professional:<div className="saas-grid"><SaasSelect label="Tipo profesional" value={values.professionalTypeId||"none"} items={{none:"Sin tipo asignado",...Object.fromEntries(types.filter(item=>item.active||item.id===original.professionalTypeId).map(item=>[item.id,item.name+(!item.active?" (inactivo)":"")]))}} onChange={value=>form.setValue("professionalTypeId",value==="none"?"":value,{shouldDirty:true})}/>
 {text("registration","Registro profesional")}<div className="col-span-full"><SpecialtySelection catalog={catalog} typeId={values.professionalTypeId} value={values.specialtyIds} onChange={ids=>form.setValue("specialtyIds",ids,{shouldDirty:true,shouldValidate:form.formState.isSubmitted})} error={errors.specialtyIds?.message}/></div>
 <SaasSelect label="Estado profesional" statusKind="professional" value={values.state} items={professionalStates} onChange={value=>form.setValue("state",value as Values["state"],{shouldDirty:true})}/>
 {["VACATION","LEAVE"].includes(values.state)&&<div className="saas-grid">{text("from","Fecha de inicio","date")}{text("to","Fecha de finalización","date")}</div>}
 <p className="saas-hint col-span-full">Durante unas vacaciones o un permiso no se pueden agendar citas con el profesional. Las que ya estaban no se cancelan ni se modifican las atenciones históricas.</p></div>,
 sites:<div className="saas-stack">{limitable?<div className="saas-grid"><SaasSelect id="scope" label="Alcance" value={values.scope} items={staffScopeLabels} error={errors.scope?.message} onChange={value=>form.setValue("scope",value as StaffScope,{shouldDirty:true,shouldValidate:form.formState.isSubmitted})}/><p className="saas-hint col-span-full">{values.scope==="sedes"?"Solo ve lo de sus sedes: consultorios, citas, stock, movimientos, órdenes y esterilización. Los pacientes y su historia clínica no se limitan por sede.":"Ve todas las sedes de la clínica. Las sedes asignadas son las de su trabajo habitual."}</p></div>:user?.role==="admin"?<p className="saas-hint">El administrador siempre ve toda la clínica.</p>:null}<Field data-invalid={Boolean(errors.siteIds)} data-validation-field="siteIds"><FieldLabel>Sedes asignadas</FieldLabel><div className="saas-checks">{(profile?.branches??organization.branches).filter(site=>organization.branches.some(item=>item.id===site.id)||values.siteIds.includes(site.id)).map(site=><label className="saas-check" key={site.id}><Checkbox checked={values.siteIds.includes(site.id)} disabled={!organization.branches.some(item=>item.id===site.id)} onCheckedChange={checked=>form.setValue("siteIds",checked?[...new Set([...values.siteIds,site.id])]:values.siteIds.filter(id=>id!==site.id),{shouldDirty:true})}/>{site.name}{!organization.branches.some(item=>item.id===site.id)&&" (inactiva · asociación conservada)"}</label>)}</div>{!profile?.branches.length&&<p className="saas-hint">No hay sedes registradas.</p>}<FieldError>{errors.siteIds?.message}</FieldError></Field></div>
 }
 function close(){if(!form.formState.isSubmitting&&(!form.formState.isDirty||confirm("¿Descartar los cambios del perfil?")))onClose()}
 return <Dialog open onOpenChange={open=>!open&&close()}><DialogContent variant="wide" className="saas-scope"><DialogHeader><DialogTitle>{createProfessional?"Registrar profesional":"Editar perfil"}</DialogTitle><DialogDescription>Datos personales y profesionales. Las credenciales y los roles se administran en Gestionar acceso.</DialogDescription></DialogHeader><DialogBody ref={root}><form id="staff-profile-form" noValidate onSubmit={event=>void form.handleSubmit(save,invalid=>{const field=groups.flatMap(group=>group.fields).find(field=>field in invalid);if(field)reveal(field)})(event)}>
 {groups.map(group=><section className="saas-accordion" key={group.id}><button type="button" aria-expanded={accordion.open===group.id} aria-controls={"profile-panel-"+group.id} onClick={()=>accordion.request(accordion.open===group.id?null:group.id)}>{group.title}<ChevronDown className="size-4"/></button><div id={"profile-panel-"+group.id} className="saas-accordion-motion" data-open={accordion.open===group.id} inert={accordion.open!==group.id} aria-hidden={accordion.open!==group.id||undefined} data-validation-panel><div><div className="saas-accordion-body">{contents[group.id as keyof typeof contents]}</div></div></div></section>)}
 {failure&&<p role="alert" className="text-destructive">{failure}</p>}</form></DialogBody><DialogFooter><Button variant="outline" disabled={form.formState.isSubmitting} onClick={close}>Cancelar</Button><Button form="staff-profile-form" type="submit" disabled={form.formState.isSubmitting}>Guardar perfil</Button></DialogFooter></DialogContent></Dialog>
}
