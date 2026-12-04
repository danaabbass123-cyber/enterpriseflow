export interface ProblemDetails {
  title?: string
  status?: number
  code?: string
  errors?: Record<string, string[]>
}