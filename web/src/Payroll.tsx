import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, InputNumber, Popconfirm, Select, Space, Table, Tag } from 'antd';
import { ApiError, api, dateLabel, download, json, money, today, type Session } from './api';
import type { Line, Payslip, Period } from './types';
import { Failure } from './ui';

export function Payroll({ session }: { session: Session }) {
  const token = session.accessToken;
  const canRead = session.permissions.includes('payroll.read');
  const canManage = session.permissions.includes('payroll.manage-periods');
  const qc = useQueryClient();
  const [selection, setSelection] = useState<{ periodId: number; workerId: number }>();
  const periods = useQuery({
    queryKey: ['periods'], enabled: canRead, queryFn: () => api<Period[]>('/api/payroll/periods', token),
  });
  const lines = useQuery({
    queryKey: ['lines'], enabled: session.permissions.includes('production.read'),
    queryFn: () => api<Line[]>('/api/production/lines', token),
  });
  const payslip = useQuery({
    queryKey: ['payslip', selection], enabled: canRead && Boolean(selection),
    queryFn: () => api<Payslip>(`/api/payroll/periods/${selection!.periodId}/workers/${selection!.workerId}/payslip`, token),
  });
  const add = useMutation({
    mutationFn: (dates: { fromDate: string; toDate: string }) => api<Period>('/api/payroll/periods', token, json('POST', dates)),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['periods'] }),
  });
  const lock = useMutation({
    mutationFn: (id: number) => api<void>(`/api/payroll/periods/${id}/lock`, token, json('PUT')),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['periods'] }),
  });
  const approve = useMutation({
    mutationFn: (values: { lineId: number; workDate: string }) =>
      api<{ approved: number }>('/api/payroll/approvals', token, json('POST', values)),
  });
  const adjust = useMutation({
    mutationFn: ({ originalId, ...input }: { originalId: number; goodQuantityDelta: number; workDate: string; reason: string }) =>
      api<{ id: number }>(`/api/payroll/output/${originalId}/adjustments`, token, json('POST', input)),
  });
  const exportFile = useMutation({ mutationFn: ({ path, filename }: { path: string; filename: string }) =>
    download(path, filename, token) });
  return <div className="stack">
    <div className="section-heading"><div><h1>Lương khoán</h1><p>Duyệt sản lượng và đối chiếu phiếu lương theo bó.</p></div></div>
    <Failure error={lines.error || periods.error || payslip.error || add.error || approve.error || adjust.error || exportFile.error} />
    {lock.error instanceof ApiError && lock.error.problem.detail === 'unapproved_output'
      ? <Alert type="warning" showIcon message="Kỳ này còn sản lượng chưa duyệt"
          description="Quản đốc cần duyệt các dòng sản lượng trước khi kế toán khóa kỳ." />
      : <Failure error={lock.error} />}
    {session.permissions.includes('payroll.approve-output') && <Card title="Duyệt sản lượng theo ngày" className="form-card">
      <Form layout="vertical" initialValues={{ workDate: today() }} onFinish={(values) => approve.mutate(values)}>
        <Form.Item label="Chuyền" name="lineId" rules={[{ required: true }]}>
          <Select options={lines.data?.map(line => ({ value: line.id, label: line.name }))} /></Form.Item>
        <Form.Item label="Ngày sản xuất" name="workDate" rules={[{ required: true }]}><Input type="date" /></Form.Item>
        <Button htmlType="submit" type="primary" loading={approve.isPending}>Duyệt sản lượng</Button>
      </Form>
      {approve.data && <Alert className="result" type="success" message={`Đã duyệt ${approve.data.approved} dòng`} />}
    </Card>}
    {session.permissions.includes('payroll.adjust-output') && <Card title="Điều chỉnh sản lượng" className="form-card">
      <Form layout="vertical" initialValues={{ workDate: today() }} onFinish={(values) => adjust.mutate(values)}>
        <Form.Item label="Mã dòng gốc" name="originalId" rules={[{ required: true }]}><InputNumber min={1} /></Form.Item>
        <Form.Item label="Số lượng tăng hoặc giảm" name="goodQuantityDelta" rules={[{ required: true }]}><InputNumber precision={0} /></Form.Item>
        <Form.Item label="Ngày điều chỉnh" name="workDate" rules={[{ required: true }]}><Input type="date" /></Form.Item>
        <Form.Item label="Lý do" name="reason" rules={[{ required: true }]}><Input.TextArea maxLength={500} /></Form.Item>
        <Button htmlType="submit" loading={adjust.isPending}>Tạo dòng điều chỉnh</Button>
      </Form>
      {adjust.data && <Alert className="result" type="success" message={`Đã tạo dòng điều chỉnh #${adjust.data.id}`} />}
    </Card>}
    {canRead && <Card title="Kỳ lương">
      {canManage && <Form layout="inline" className="period-form" onFinish={(values) => add.mutate(values)}>
        <Form.Item label="Từ ngày" name="fromDate" rules={[{ required: true }]}><Input type="date" /></Form.Item>
        <Form.Item label="Đến ngày" name="toDate" rules={[{ required: true }]}><Input type="date" /></Form.Item>
        <Button htmlType="submit" loading={add.isPending}>Tạo kỳ lương</Button>
      </Form>}
      <Table rowKey="id" pagination={false} loading={periods.isPending} dataSource={periods.data} scroll={{ x: 480 }}
        columns={[
          { title: 'Kỳ', render: (_, row) => `${dateLabel(row.fromDate)} – ${dateLabel(row.toDate)}` },
          { title: 'Trạng thái', render: (_, row) => <Tag color={row.lockedAt ? 'default' : 'green'}>{row.lockedAt ? 'Đã khóa' : 'Đang mở'}</Tag> },
          { title: 'Thao tác', render: (_, row) => <Space wrap>
            {canManage && !row.lockedAt && <Popconfirm title="Khóa kỳ và giữ nguyên dữ liệu của kỳ này?"
              okText="Xác nhận khóa" cancelText="Hủy" onConfirm={() => lock.mutate(row.id)}>
              <Button loading={lock.isPending}>Khóa kỳ</Button></Popconfirm>}
            <Button onClick={() => exportFile.mutate({ path: `/api/reports/payroll/${row.id}.xlsx`, filename: `luong-${row.id}.xlsx` })}>Excel</Button>
          </Space> },
        ]} />
    </Card>}
    {canRead && <Card title="Phiếu lương theo công nhân">
      <Form layout="inline" className="period-form" onFinish={setSelection}>
        <Form.Item label="Kỳ lương" name="periodId" rules={[{ required: true }]}><Select
          options={periods.data?.map(period => ({ value: period.id, label: `${dateLabel(period.fromDate)} – ${dateLabel(period.toDate)}` }))} /></Form.Item>
        <Form.Item label="Mã công nhân (ID)" name="workerId" rules={[{ required: true }]}><InputNumber min={1} /></Form.Item>
        <Button htmlType="submit" type="primary">Xem phiếu lương</Button>
      </Form>
      {payslip.data && <div className="stack">
        <div className="toolbar"><strong>Tổng lương {money.format(payslip.data.total)}</strong>
          <Button onClick={() => exportFile.mutate({
            path: `/api/reports/payroll/${selection!.periodId}/workers/${selection!.workerId}/payslip.pdf`,
            filename: `phieu-luong-${selection!.workerId}.pdf`,
          })}>Tải PDF</Button></div>
        <Table rowKey="entryId" size="small" scroll={{ x: 550 }} pagination={{ hideOnSinglePage: true }} dataSource={payslip.data.lines} columns={[
          { title: 'Mã bó', dataIndex: 'bundleQrCode' }, { title: 'Công đoạn', dataIndex: 'operationName' },
          { title: 'Ngày', render: (_, row) => dateLabel(row.workDate) }, { title: 'Số đạt', dataIndex: 'goodQuantity' },
          { title: 'Thành tiền', render: (_, row) => money.format(row.amount) },
        ]} />
      </div>}
    </Card>}
  </div>;
}
