import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { Alert, Button, Card, Form, Input, InputNumber, Select, Space, Tag } from 'antd';
import { BundleLabels, OperationTable, OrderQueue, OrderTicket } from './order-board';
import { ApiError, api, json, today, type Session } from './api';
import type { Bundle, BundleLookup, Defect, Order, OrderProgress, Output, RouteStep, Worker } from './types';
import { EmptyResult, Failure, Load } from './ui';
import { QrCamera } from './qr-camera';

type OutputForm = {
  operationId: number; workerId: number; goodQuantity: number; workDate: string; defects?: Defect[];
};

export function Dashboard({ session, onRecord }: { session: Session; onRecord: () => void }) {
  const qc = useQueryClient();
  const token = session.accessToken;
  const [orderId, setOrderId] = useState<number>();
  const [live, setLive] = useState(false);
  const orders = useQuery({ queryKey: ['orders'], queryFn: () => api<Order[]>('/api/production/orders', token) });
  const active = orders.data?.find(order => order.id === orderId) ?? orders.data?.[0];
  const id = active?.id;
  const lineId = active?.lineId;
  const progress = useQuery({
    queryKey: ['progress', id], enabled: Boolean(id),
    queryFn: () => api<OrderProgress>(`/api/production/orders/${id}/progress`, token),
  });
  const route = useQuery({
    queryKey: ['route', id], enabled: Boolean(id),
    queryFn: () => api<RouteStep[]>(`/api/production/orders/${id}/route`, token),
  });
  const bundles = useQuery({
    queryKey: ['bundles', id], enabled: Boolean(id),
    queryFn: () => api<Bundle[]>(`/api/production/orders/${id}/bundles`, token),
  });

  useEffect(() => {
    if (!lineId) return;
    let activeSubscription = true;
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/production', { accessTokenFactory: () => token })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.None)
      .build();
    async function subscribe() {
      await connection.invoke('SubscribeToLine', lineId);
      if (activeSubscription) {
        setLive(true);
        void qc.invalidateQueries({ queryKey: ['progress', id] });
      }
    }
    connection.on('OutputChanged', () => void qc.invalidateQueries({ queryKey: ['progress', id] }));
    connection.on('WorkOrderStatusChanged', () => {
      void qc.invalidateQueries({ queryKey: ['orders'] });
      void qc.invalidateQueries({ queryKey: ['progress', id] });
    });
    connection.onreconnecting(() => activeSubscription && setLive(false));
    connection.onclose(() => activeSubscription && setLive(false));
    connection.onreconnected(() => void subscribe().catch(() => activeSubscription && setLive(false)));
    void connection.start().then(subscribe).catch(() => activeSubscription && setLive(false));
    return () => {
      activeSubscription = false;
      setLive(false);
      void connection.stop();
    };
  }, [token, lineId, id, qc]);

  const date = today();
  return <div className="stack production-board">
    <header className="section-heading">
      <div><h1>Tiến độ sản xuất</h1>
        <p>Theo dõi lệnh may, công đoạn và hạn giao</p></div>
      <div className="board-actions">
        <span className={live ? 'live-status connected' : 'live-status'} role="status">
          {live ? 'Đang kết nối trực tiếp' : 'Chưa kết nối trực tiếp'}</span>
        {session.permissions.includes('production.write') &&
          <Button type="primary" onClick={onRecord}>Ghi sản lượng</Button>}
      </div>
    </header>
    <Load pending={orders.isPending} error={orders.error} />
    {orders.data?.length === 0 && <EmptyResult label="Chưa có lệnh sản xuất" />}
    {active && <>
      <div className="board-filter">
        <label htmlFor="order-select">Lệnh sản xuất</label>
        <Select id="order-select" value={id} onChange={setOrderId}
          options={orders.data?.map(order => ({ value: order.id, label: `${order.code} / ${order.productName}` }))} />
      </div>
      <Failure error={progress.error || route.error || bundles.error} />
      <div className="board-grid">
        <div className="stack board-main">
          <OrderTicket order={active} progress={progress.data} operations={route.data ?? []} today={date} />
          <OperationTable operations={route.data ?? []} progress={progress.data} loading={route.isPending} />
        </div>
        <div className="stack board-side">
          <OrderQueue orders={orders.data ?? []} selectedId={active.id} choose={setOrderId} today={date} />
          <BundleLabels bundles={bundles.data ?? []} loading={bundles.isPending} />
        </div>
      </div>
    </>}
  </div>;
}

export function RecordProduction({ session }: { session: Session }) {
  const token = session.accessToken;
  const qc = useQueryClient();
  const [qr, setQr] = useState('');
  const [entryId, setEntryId] = useState<number | null>(null);
  const [editing, setEditing] = useState<Output | null>(null);
  const [form] = Form.useForm<OutputForm>();
  const lookup = useMutation({
    mutationFn: (code: string) => api<BundleLookup>(`/api/production/bundles/by-qr/${encodeURIComponent(code.trim())}`, token),
    onSuccess: () => {
      setEditing(null);
      setEntryId(null);
      form.setFieldsValue({ operationId: undefined, workerId: undefined, goodQuantity: 0, workDate: today(), defects: [] });
    },
  });
  const bundle = lookup.data;
  const route = useQuery({
    queryKey: ['route', bundle?.workOrderId], enabled: Boolean(bundle),
    queryFn: () => api<RouteStep[]>(`/api/production/orders/${bundle!.workOrderId}/route`, token),
  });
  const workers = useQuery({
    queryKey: ['workers', bundle?.lineId], enabled: Boolean(bundle),
    queryFn: () => api<Worker[]>(`/api/production/lines/${bundle!.lineId}/workers`, token),
  });
  const read = useMutation({
    mutationFn: () => api<Output>(`/api/production/output/${entryId}`, token),
    onSuccess: (entry) => {
      if (entry.bundleId !== bundle?.bundleId) return;
      setEditing(entry);
      form.setFieldsValue(entry);
    },
  });
  const save = useMutation({
    mutationFn: (values: OutputForm) => {
      const output = {
        ...values, bundleId: bundle!.bundleId, defects: values.defects ?? [],
        defectQuantity: values.defects?.reduce((sum, defect) => sum + defect.quantity, 0) ?? 0,
      };
      const body = editing ? { output, rowVersion: editing.rowVersion } : output;
      return api<Output>(editing ? `/api/production/output/${editing.id}` : '/api/production/output',
        token, json(editing ? 'PUT' : 'POST', body));
    },
    onSuccess: (entry) => {
      setEntryId(entry.id);
      if (editing) setEditing(entry);
      void qc.invalidateQueries({ queryKey: ['progress'] });
    },
  });
  return <div className="stack">
    <div className="section-heading"><div><h1>Ghi sản lượng</h1><p>Quét mã bó hoặc nhập mã từ tem QR.</p></div></div>
    <Card className="form-card">
      <form className="toolbar" onSubmit={(event) => { event.preventDefault(); if (qr.trim()) lookup.mutate(qr); }}>
        <label htmlFor="bundle-qr">Mã QR bó</label>
        <Input id="bundle-qr" value={qr} onChange={(event) => setQr(event.target.value)} />
        <Button htmlType="submit" loading={lookup.isPending}>Tìm bó</Button>
      </form>
      <QrCamera onScan={(code) => { setQr(code); lookup.mutate(code); }} />
      <Failure error={lookup.error} />
      {bundle && <div className="stack entry-form">
        <Tag color="green">Bó {bundle.number} · {bundle.quantity} sản phẩm</Tag>
        <div className="toolbar">
          <label htmlFor="entry-id">Mã dòng</label>
          <InputNumber id="entry-id" min={1} value={entryId} onChange={setEntryId} />
          <Button disabled={!entryId} loading={read.isPending} onClick={() => read.mutate()}>Tải dòng để sửa</Button>
          {editing && <Button onClick={() => { setEditing(null); form.resetFields(); }}>Ghi dòng mới</Button>}
        </div>
        <Failure error={read.error || route.error || workers.error} />
        {read.data && read.data.bundleId !== bundle.bundleId && <Alert type="warning" message="Dòng sản lượng thuộc bó khác." />}
        <Form<OutputForm> form={form} layout="vertical" initialValues={{ workDate: today(), goodQuantity: 0 }}
          onFinish={(values) => save.mutate(values)}>
          <Form.Item label="Công đoạn" name="operationId" rules={[{ required: true }]}>
            <Select disabled={Boolean(editing)} options={route.data?.map(step => ({ value: step.id, label: step.name }))} />
          </Form.Item>
          <Form.Item label="Công nhân" name="workerId" rules={[{ required: true }]}>
            <Select options={workers.data?.map(worker => ({ value: worker.id, label: `${worker.code} · ${worker.name}` }))} />
          </Form.Item>
          <Form.Item label="Ngày sản xuất" name="workDate" rules={[{ required: true }]}><Input type="date" disabled={Boolean(editing)} /></Form.Item>
          <Form.Item label="Số đạt" name="goodQuantity" rules={[{ required: true }]}><InputNumber min={0} precision={0} /></Form.Item>
          <Form.List name="defects">{(fields, { add, remove }) => <>
            {fields.map(({ key, name }) => <div className="toolbar defect-row" key={key}>
              <Form.Item label="Mã lỗi" name={[name, 'defectCode']} rules={[{ required: true }]}><Input maxLength={60} /></Form.Item>
              <Form.Item label="Số lỗi" name={[name, 'quantity']} rules={[{ required: true }]}><InputNumber min={1} precision={0} /></Form.Item>
              <Button onClick={() => remove(name)}>Bỏ mã lỗi</Button>
            </div>)}
            <Space wrap><Button onClick={() => add({ quantity: 1 })}>Thêm mã lỗi</Button>
              <Button htmlType="submit" type="primary" loading={save.isPending}>{editing ? 'Lưu chỉnh sửa' : 'Ghi sản lượng'}</Button></Space>
          </>}</Form.List>
        </Form>
        {save.error instanceof ApiError && save.error.problem.detail === 'stale_version'
          ? <Alert type="warning" showIcon message="Dòng này vừa được cập nhật"
              description="Tải lại dòng trước khi lưu chỉnh sửa." />
          : save.error instanceof ApiError && save.error.problem.detail === 'period_locked'
            ? <Alert type="error" showIcon message="Kỳ lương đã khóa"
                description="Trao đổi với quản đốc nếu cần ghi dòng điều chỉnh." />
            : <Failure error={save.error} />}
        {save.data && <Alert type="success" showIcon message={`Đã lưu sản lượng #${save.data.id}`} />}
      </div>}
    </Card>
  </div>;
}
