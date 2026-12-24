export type Session = {
  accessToken: string;
  username: string;
  permissions: string[];
  lineId: number | null;
  expiresAt: string;
};

type Problem = { title?: string; detail?: string; errors?: unknown };
export class ApiError extends Error {
  constructor(readonly status: number, readonly problem: Problem) {
    super(problem.detail || problem.title || `HTTP ${status}`);
  }
}

async function request(path: string, token?: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  if (token) headers.set('Authorization', `Bearer ${token}`);
  if (typeof init.body === 'string') headers.set('Content-Type', 'application/json');
  const response = await fetch(path, { ...init, headers });
  if (!response.ok) {
    const problem = await response.json().catch(() => ({})) as Problem;
    throw new ApiError(response.status, problem);
  }
  return response;
}

export async function api<T>(path: string, token?: string, init?: RequestInit): Promise<T> {
  const response = await request(path, token, init);
  return (response.status === 204 ? undefined : await response.json()) as T;
}

export function json(method: string, body?: unknown): RequestInit {
  return { method, body: body === undefined ? undefined : JSON.stringify(body) };
}

export async function download(path: string, fileName: string, token: string) {
  const response = await request(path, token);
  const url = URL.createObjectURL(await response.blob());
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function today() {
  return new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date());
}

export const money = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' });
export const quantity = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 });

export function messageOf(error: unknown) {
  return error instanceof Error ? error.message : 'Có lỗi khi xử lý yêu cầu.';
}
