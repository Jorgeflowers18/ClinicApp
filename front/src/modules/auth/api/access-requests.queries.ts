import { useMutation, useQuery } from "@tanstack/react-query"

import { queryClient } from "@/shared/lib/query-client"
import type { AccessRequest } from "@/modules/saas/types"

import { accessRequestsApi } from "./access-requests.api"
import type { AccessRequestReviewStatus } from "./access-requests.contract"

export const accessRequestsKeys = {
  all: ["access-requests"] as const,
}

export function useAccessRequests(options: { enabled?: boolean } = {}) {
  return useQuery({ queryKey: accessRequestsKeys.all, queryFn: ({ signal }) => accessRequestsApi.list(signal), enabled: options.enabled })
}

/** Deja la solicitud actualizada en la lista al instante y vuelve a pedirla (el orden cambia). */
function remember(request: AccessRequest) {
  queryClient.setQueryData<AccessRequest[]>(accessRequestsKeys.all, current =>
    current?.map(item => item.id === request.id ? request : item))
  void queryClient.invalidateQueries({ queryKey: accessRequestsKeys.all })
}

export function useChangeAccessRequestStatus() {
  return useMutation({
    mutationFn: ({ id, status, personId }: { id: string; status: AccessRequestReviewStatus; personId?: string }) =>
      accessRequestsApi.changeStatus(id, status, personId),
    onSuccess: remember,
  })
}

export function useLinkAccessRequest() {
  return useMutation({
    mutationFn: ({ id, userId }: { id: string; userId: string }) => accessRequestsApi.link(id, userId),
    onSuccess: remember,
  })
}
