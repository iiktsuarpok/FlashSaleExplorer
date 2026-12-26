import type {
  AdminFlashSale,
  AuditLogEntry,
  CurrentUser,
  DashboardSummary,
  FlashSaleUpsertRequest,
  IngestionCandidate,
  IngestionRecord,
  ManualVerificationRequest,
  CandidateEditRequest,
  PagedResult,
  ProblemDetails,
  PublicFlashSaleCard,
  PublicFlashSaleDetail,
  PublicRetailer,
  Retailer,
  RetailerUpsertRequest,
} from './types'

export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? `Request failed (${status})`)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }
}

let cachedCsrfToken: string | null = null

export function clearCsrfToken(): void {
  cachedCsrfToken = null
}

async function ensureCsrfToken(): Promise<string> {
  if (cachedCsrfToken) {
    return cachedCsrfToken
  }
  const resp = await fetch('/api/auth/csrf', { credentials: 'include' })
  if (!resp.ok) {
    throw await parseError(resp)
  }
  const data = (await resp.json()) as { token: string }
  cachedCsrfToken = data.token
  return cachedCsrfToken
}

async function parseError(resp: Response): Promise<ApiError> {
  const contentType = resp.headers.get('content-type') ?? ''
  if (contentType.includes('json')) {
    try {
      const problem = (await resp.json()) as ProblemDetails
      return new ApiError(resp.status, problem)
    } catch {
      // Fall through to generic message.
    }
  }
  return new ApiError(resp.status, { title: resp.statusText || 'Request failed', status: resp.status })
}

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const method = (init.method ?? 'GET').toUpperCase()
  const headers = new Headers(init.headers)

  if (init.body !== undefined && !(init.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json')
  }

  if (method !== 'GET' && method !== 'HEAD') {
    const token = await ensureCsrfToken()
    headers.set('X-CSRF-TOKEN', token)
  }

  const resp = await fetch(path, {
    ...init,
    method,
    headers,
    credentials: 'include',
  })

  if (!resp.ok) {
    throw await parseError(resp)
  }

  if (resp.status === 204) {
    return undefined as T
  }

  return (await resp.json()) as T
}

function buildQuery(params: Record<string, string | number | boolean | undefined | null>): string {
  const search = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && v !== '') {
      search.set(k, String(v))
    }
  }
  const s = search.toString()
  return s ? `?${s}` : ''
}

export const api = {
  auth: {
    me: () => request<CurrentUser>('/api/auth/me'),
    login: async (email: string, password: string) => {
      const user = await request<CurrentUser>('/api/auth/login', {
        method: 'POST',
        body: JSON.stringify({ email, password }),
      })
      clearCsrfToken()
      await ensureCsrfToken()
      return user
    },
    logout: async () => {
      await request<void>('/api/auth/logout', { method: 'POST' })
      clearCsrfToken()
    },
  },
  public: {
    retailers: () => request<PublicRetailer[]>('/api/public/retailers'),
    sales: (params: {
      search?: string
      retailerId?: string
      category?: string
      channel?: string
      status?: string
      page?: number
      pageSize?: number
    }) => request<PagedResult<PublicFlashSaleCard>>(`/api/public/sales${buildQuery(params)}`),
    saleDetail: (id: string) => request<PublicFlashSaleDetail>(`/api/public/sales/${id}`),
  },
  admin: {
    dashboard: () => request<DashboardSummary>('/api/admin/dashboard'),
    ingestion: {
      importFile: (file: File) => {
        const form = new FormData()
        form.append('file', file)
        return request<IngestionRecord>('/api/admin/ingestion/import', {
          method: 'POST',
          body: form,
        })
      },
      submitUrl: (url: string) =>
        request<IngestionRecord>('/api/admin/ingestion/urls', {
          method: 'POST',
          body: JSON.stringify({ url }),
        }),
      records: (page = 1, pageSize = 20) =>
        request<PagedResult<IngestionRecord>>(`/api/admin/ingestion/records${buildQuery({ page, pageSize })}`),
      candidates: (params: {
        status?: string
        classification?: string
        page?: number
        pageSize?: number
      }) => request<PagedResult<IngestionCandidate>>(
        `/api/admin/ingestion/candidates${buildQuery(params)}`
      ),
      getCandidate: (id: string) =>
        request<IngestionCandidate>(`/api/admin/ingestion/candidates/${id}`),
      getRaw: async (id: string) => {
        const resp = await fetch(`/api/admin/ingestion/candidates/${id}/raw`, { credentials: 'include' })
        if (!resp.ok) throw await parseError(resp)
        return await resp.text()
      },
      updateCandidate: (id: string, payload: CandidateEditRequest) =>
        request<IngestionCandidate>(`/api/admin/ingestion/candidates/${id}`, {
          method: 'PUT',
          body: JSON.stringify(payload),
        }),
      approveCandidate: (id: string, payload: CandidateEditRequest) =>
        request<unknown>(`/api/admin/ingestion/candidates/${id}/approve`, {
          method: 'POST',
          body: JSON.stringify(payload),
        }),
      rejectCandidate: (id: string) =>
        request<void>(`/api/admin/ingestion/candidates/${id}/reject`, { method: 'POST' }),
      reprocessCandidate: (id: string) =>
        request<void>(`/api/admin/ingestion/candidates/${id}/reprocess`, { method: 'POST' }),
      resolveDuplicate: (id: string, action: string, existingFlashSaleId?: string) =>
        request<void>(`/api/admin/ingestion/candidates/${id}/duplicate`, {
          method: 'POST',
          body: JSON.stringify({
            action,
            existingFlashSaleId: existingFlashSaleId || null,
          }),
        }),
    },
    auditLogs: (page = 1, pageSize = 25) =>
      request<PagedResult<AuditLogEntry>>(`/api/admin/audit-logs${buildQuery({ page, pageSize })}`),
    retailers: {
      list: (includeDeleted = false, search?: string) =>
        request<Retailer[]>(`/api/admin/retailers${buildQuery({ includeDeleted, search })}`),
      create: (payload: RetailerUpsertRequest) =>
        request<Retailer>('/api/admin/retailers', { method: 'POST', body: JSON.stringify(payload) }),
      update: (id: string, payload: RetailerUpsertRequest) =>
        request<Retailer>(`/api/admin/retailers/${id}`, { method: 'PUT', body: JSON.stringify(payload) }),
      softDelete: (id: string) => request<void>(`/api/admin/retailers/${id}`, { method: 'DELETE' }),
      restore: (id: string) => request<Retailer>(`/api/admin/retailers/${id}/restore`, { method: 'POST' }),
    },
    sales: {
      list: (params: {
        includeDeleted?: boolean
        publicationStatus?: string
        lifecycleStatus?: string
        retailerId?: string
        category?: string
        search?: string
        page?: number
        pageSize?: number
      }) => request<PagedResult<AdminFlashSale>>(`/api/admin/sales${buildQuery(params)}`),
      get: (id: string) => request<AdminFlashSale>(`/api/admin/sales/${id}`),
      create: (payload: FlashSaleUpsertRequest) =>
        request<AdminFlashSale>('/api/admin/sales', { method: 'POST', body: JSON.stringify(payload) }),
      update: (id: string, payload: FlashSaleUpsertRequest) =>
        request<AdminFlashSale>(`/api/admin/sales/${id}`, { method: 'PUT', body: JSON.stringify(payload) }),
      publish: (id: string, acknowledgeUnknownChannel = false) =>
        request<AdminFlashSale>(`/api/admin/sales/${id}/publish`, {
          method: 'POST',
          body: JSON.stringify({ acknowledgeUnknownChannel }),
        }),
      unpublish: (id: string) => request<AdminFlashSale>(`/api/admin/sales/${id}/unpublish`, { method: 'POST' }),
      reject: (id: string) => request<AdminFlashSale>(`/api/admin/sales/${id}/reject`, { method: 'POST' }),
      verify: (id: string, payload: ManualVerificationRequest) =>
        request<AdminFlashSale>(`/api/admin/sales/${id}/verify`, {
          method: 'POST',
          body: JSON.stringify(payload),
        }),
      softDelete: (id: string) => request<void>(`/api/admin/sales/${id}`, { method: 'DELETE' }),
      restore: (id: string) => request<AdminFlashSale>(`/api/admin/sales/${id}/restore`, { method: 'POST' }),
    },
  },
}
