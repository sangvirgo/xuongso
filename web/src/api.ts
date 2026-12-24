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

export function dateLabel(day: string) {
  return day.split('-').reverse().join('/');
}

export function hourLabel(hour: string) {
  const [day, time] = hour.split('T');
  return `${dateLabel(day)} ${time.slice(0, 5)}`;
}

const problemText: Record<string, string> = {
  not_found: 'Không tìm thấy dữ liệu.',
  period_locked: 'Kỳ lương đã khóa.',
  stale_version: 'Dữ liệu vừa được người khác cập nhật. Tải lại rồi thử lại.',
  approved_entry: 'Dòng sản lượng đã duyệt nên không sửa được.',
  immutable_adjustment: 'Không sửa được dòng điều chỉnh.',
  immutable_output_fields: 'Không đổi được bó, công đoạn hoặc ngày của dòng đã ghi.',
  operation_not_in_route: 'Công đoạn không thuộc quy trình của mã hàng.',
  worker_not_found: 'Không tìm thấy công nhân.',
  invalid_defect_breakdown: 'Tổng số lỗi không khớp với từng mã lỗi.',
  operation_sequence_violation: 'Sản lượng không khớp với công đoạn trước hoặc sau.',
  invalid_adjustment: 'Dòng điều chỉnh cần số lượng khác 0 và lý do.',
  open_period_required: 'Ngày điều chỉnh phải thuộc kỳ lương đang mở.',
  original_entry_required: 'Chỉ điều chỉnh được dòng sản lượng gốc.',
  original_not_finalized: 'Dòng gốc chưa được duyệt.',
  negative_original_total: 'Điều chỉnh làm sản lượng của dòng gốc bị âm.',
  adjustment_outside_bundle_quantity: 'Điều chỉnh làm sản lượng nằm ngoài số lượng của bó.',
  insufficient_stock: 'Tồn kho không đủ.',
  issue_not_pending: 'Phiếu này không còn chờ duyệt.',
  bom_required: 'Mã hàng chưa có định mức cho vật tư này.',
  invalid_quantity: 'Số lượng không hợp lệ.',
  NegativeQuantity: 'Số lượng không được âm.',
  InactiveWorker: 'Công nhân đã ngừng làm việc.',
  WorkerFromOtherLine: 'Công nhân không thuộc chuyền của lệnh này.',
  BundleQuantityExceeded: 'Tổng sản lượng vượt số lượng của bó.',
  PreviousOperationExceeded: 'Sản lượng vượt công đoạn trước.',
  BelowNextOperation: 'Sản lượng thấp hơn công đoạn sau.',
  NegativeOperationTotal: 'Tổng sản lượng của công đoạn bị âm.',
  'Invalid username or password.': 'Sai tài khoản hoặc mật khẩu.',
  'Payroll periods cannot overlap.': 'Kỳ lương bị trùng ngày với kỳ đã có.',
  'Invalid payroll period dates.': 'Ngày của kỳ lương không hợp lệ.',
  'Select a date range of at most 366 days.': 'Chọn khoảng ngày hợp lệ, tối đa 366 ngày.',
  'From date must be on or before to date.': 'Từ ngày phải trước hoặc trùng đến ngày.',
};

export function messageOf(error: unknown) {
  if (error instanceof ApiError) {
    const { detail, title } = error.problem;
    const known = problemText[detail ?? ''] ?? problemText[title ?? ''];
    if (known) return known;
    if (error.status === 401) return 'Phiên đăng nhập đã hết hạn. Đăng nhập lại để tiếp tục.';
    if (error.status === 403) return 'Tài khoản không có quyền thực hiện thao tác này.';
  }
  return error instanceof Error ? error.message : 'Có lỗi khi xử lý yêu cầu.';
}
