import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, InputNumber, Select, Table } from 'antd';
import { ApiError, api, dateLabel, download, hourLabel, json, quantity, today, type Session } from './api';
import type { Line, Order } from './types';
import { Failure } from './ui';

type ImportKind = 'catalog' | 'workers' | 'bom';
type ImportError = { row: number; worksheet: string; message: string };
type Metrics = { lineId: number; hour?: string; date?: string; goodQuantity: number; earnedMinutes: number;
  headcount: number; workingMinutes: number | null; efficiency: number | null };
type DefectMetric = { operationId?: number; workerId?: number; operationName?: string; workerName?: string;
  defectCode: string; quantity: number; cumulativePercent: number };

export function ExcelImport({ session }: { session: Session }) {
  const [kind, setKind] = useState<ImportKind>('catalog');
  const [file, setFile] = useState<File>();
  const upload = useMutation({
    mutationFn: () => {
      const data = new FormData();
      if (file) data.append('file', file);
      return api<{ importedRows: number }>(`/api/import/${kind}`, session.accessToken, { method: 'POST', body: data });
    },
  });
  const errors = upload.error instanceof ApiError && Array.isArray(upload.error.problem.errors)
    ? upload.error.problem.errors as ImportError[] : [];
  return <div className="stack">
    <div className="section-heading"><div><h1>Nhập Excel</h1><p>Nhập mã hàng và công đoạn, công nhân hoặc định mức.</p></div></div>
    <Card className="form-card">
      <Form layout="vertical" onFinish={() => upload.mutate()}>
        <Form.Item label="Loại danh mục"><Select value={kind} onChange={setKind} options={[
          { value: 'catalog', label: 'Mã hàng và công đoạn' }, { value: 'workers', label: 'Công nhân' }, { value: 'bom', label: 'Định mức' },
        ]} /></Form.Item>
        <Form.Item label="Tệp Excel" htmlFor="excel-file"><input id="excel-file" type="file"
          accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
          onChange={(event) => setFile(event.currentTarget.files?.[0])} /></Form.Item>
        <Button type="primary" htmlType="submit" disabled={!file} loading={upload.isPending}>Nhập Excel</Button>
      </Form>
      {upload.data && <Alert className="result" type="success" message={`Đã nhập ${upload.data.importedRows} dòng`} />}
      {upload.error && <div className="result"><Failure error={upload.error} />
        {errors.length > 0 && <ul>{errors.map((error, index) =>
          <li key={index}>{error.worksheet}, dòng {error.row}. {error.message}</li>)}</ul>}</div>}
    </Card>
  </div>;
}

export function Reports({ session }: { session: Session }) {
  const token = session.accessToken;
  const [filters, setFilters] = useState<{ from: string; to: string; lineId?: number; workOrderId?: number }>({ from: today(), to: today() });
  const line = filters.lineId ? `&lineId=${filters.lineId}` : '';
  const order = filters.workOrderId ? `&workOrderId=${filters.workOrderId}` : '';
  const orders = useQuery({ queryKey: ['orders'], enabled: session.permissions.includes('quality.read'),
    queryFn: () => api<Order[]>('/api/production/orders', token) });
  const efficiency = useQuery({
    queryKey: ['efficiency', filters],
    queryFn: () => api<{ hourly: Metrics[]; daily: Metrics[] }>(
      `/api/reports/efficiency?from=${filters.from}&to=${filters.to}${line}`, token),
  });
  const pareto = useQuery({
    queryKey: ['pareto', filters], enabled: session.permissions.includes('quality.read'),
    queryFn: () => api<{ byOperation: DefectMetric[]; byWorker: DefectMetric[] }>(
      `/api/quality/pareto?fromDate=${filters.from}&toDate=${filters.to}${line}${order}`, token),
  });
  const lines = useQuery({ queryKey: ['lines'], queryFn: () => api<Line[]>('/api/production/lines', token) });
  const staffing = useMutation({
    mutationFn: (input: { lineId: number; workDate: string; hour: number; headcount: number; workingMinutes: number }) =>
      api<void>('/api/reports/staffing', token, json('PUT', input)),
  });
  const excel = useMutation({ mutationFn: () => download(
    `/api/reports/daily.xlsx?date=${filters.to}${line}`, `san-luong-${filters.to}.xlsx`, token) });
  return <div className="stack">
    <div className="section-heading"><div><h1>Báo cáo sản xuất</h1><p>Hiệu suất theo giờ và lỗi theo công đoạn, công nhân.</p></div></div>
    <Failure error={efficiency.error || pareto.error || lines.error || orders.error || excel.error || staffing.error} />
    <Card><Form layout="inline" initialValues={filters} className="period-form" onFinish={setFilters}>
      <Form.Item label="Từ ngày" name="from" rules={[{ required: true }]}><Input type="date" /></Form.Item>
      <Form.Item label="Đến ngày" name="to" rules={[{ required: true }]}><Input type="date" /></Form.Item>
      <Form.Item label="Chuyền" name="lineId"><Select allowClear placeholder="Tất cả"
        options={lines.data?.map(item => ({ value: item.id, label: item.name }))} /></Form.Item>
      {session.permissions.includes('quality.read') && <Form.Item label="Lệnh sản xuất (lọc lỗi)" name="workOrderId">
        <Select allowClear placeholder="Tất cả" options={orders.data?.map(item => ({
          value: item.id, label: `${item.code} / ${item.productName}`,
        }))} />
      </Form.Item>}
      <Button htmlType="submit" type="primary">Áp dụng</Button>
      <Button loading={excel.isPending} onClick={() => excel.mutate()}>Xuất Excel ngày {dateLabel(filters.to)}</Button>
    </Form></Card>
    {session.permissions.includes('catalog.manage') && <Card title="Giờ làm việc theo chuyền">
      <Form layout="inline" className="period-form" initialValues={{ workDate: today(), hour: 9, workingMinutes: 60 }}
        onFinish={(values) => staffing.mutate(values)}>
        <Form.Item label="Chuyền" name="lineId" rules={[{ required: true }]}>
          <Select options={lines.data?.map(item => ({ value: item.id, label: item.name }))} />
        </Form.Item>
        <Form.Item label="Ngày làm" name="workDate" rules={[{ required: true }]}><Input type="date" /></Form.Item>
        <Form.Item label="Giờ bắt đầu" name="hour" rules={[{ required: true }]}><InputNumber min={0} max={23} precision={0} /></Form.Item>
        <Form.Item label="Số người" name="headcount" rules={[{ required: true }]}><InputNumber min={0} precision={0} /></Form.Item>
        <Form.Item label="Phút làm việc" name="workingMinutes" rules={[{ required: true }]}><InputNumber min={0} max={60} precision={0} /></Form.Item>
        <Button htmlType="submit" loading={staffing.isPending}>Lưu giờ làm</Button>
      </Form>
      {staffing.isSuccess && <Alert type="success" message="Đã lưu giờ làm. Báo cáo cập nhật trong lần tổng hợp tiếp theo." />}
    </Card>}
    {([['Hiệu suất theo ngày', efficiency.data?.daily], ['Hiệu suất theo giờ', efficiency.data?.hourly]] as const)
      .map(([title, rows]) => <Card key={title} title={title}>
        <Table rowKey={(row) => `${row.lineId}/${row.hour ?? row.date}`} size="small" loading={efficiency.isPending}
          scroll={{ x: 640 }} pagination={{ hideOnSinglePage: true }} dataSource={rows} columns={[
            { title: 'Thời gian', render: (_, item) => item.hour ? hourLabel(item.hour) : dateLabel(item.date!) },
            { title: 'Chuyền', render: (_, item) => lines.data?.find(line => line.id === item.lineId)?.name ?? item.lineId },
            { title: 'Số đạt', dataIndex: 'goodQuantity' }, { title: 'Phút chuẩn đạt', dataIndex: 'earnedMinutes' },
            { title: 'Người', render: (_, item) => item.workingMinutes == null ? '—' : item.headcount },
            { title: 'Phút làm việc', render: (_, item) => item.workingMinutes ?? '—' },
            { title: 'Hiệu suất', render: (_, item) => item.efficiency == null ? 'Thiếu giờ làm' : `${quantity.format(item.efficiency * 100)}%` },
          ]} />
      </Card>)}
    {session.permissions.includes('quality.read') &&
      ([['Lỗi theo công đoạn', pareto.data?.byOperation], ['Lỗi theo công nhân', pareto.data?.byWorker]] as const)
        .map(([title, rows]) => <Card key={title} title={title}>
          <Table rowKey={(row) => `${row.operationId ?? row.workerId}/${row.defectCode}`} size="small"
            loading={pareto.isPending} scroll={{ x: 360 }} pagination={{ hideOnSinglePage: true }} dataSource={rows} columns={[
              { title: 'Nhóm', render: (_, item) => item.operationName ?? item.workerName },
              { title: 'Mã lỗi', dataIndex: 'defectCode' }, { title: 'Số lỗi', dataIndex: 'quantity' },
              { title: 'Tích lũy', render: (_, item) => `${quantity.format(item.cumulativePercent)}%` },
            ]} />
        </Card>)}
  </div>;
}
