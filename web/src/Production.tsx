import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { Alert, Button, Card, Form, Input, InputNumber, Progress, Select, Space, Statistic, Table, Tag } from 'antd';
import { QRCodeSVG } from 'qrcode.react';
import { api, json, quantity, today, type Session } from './api';
import type { Bundle, BundleLookup, Defect, Order, OrderProgress, Output, RouteStep, Worker } from './types';
import { EmptyResult, Failure, Load } from './ui';

type OutputForm = {
  operationId: number; workerId: number; goodQuantity: number; workDate: string; defects?: Defect[];
};

export function Dashboard({ session }: { session: Session }) {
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

  const perc = progress.data?.completionPercentage ?? 0;
  return <div className="stack">
    <div className="section-heading"><div><h1>Tiến độ sản xuất</h1><p>Sản lượng đạt theo lệnh và công đoạn</p></div>
      <Tag color={live ? 'green' : 'default'}>{live ? 'Đang kết nối trực tiếp' : 'Ngoại tuyến'}</Tag></div>
    <Load pending={orders.isPending} error={orders.error} />
    {orders.data?.length === 0 && <EmptyResult label="Chưa có lệnh sản xuất" />}
    {active && <>
      <div className="toolbar">
        <label htmlFor="order-select">Lệnh sản xuất</label>
        <Select id="order-select" value={id} onChange={setOrderId}
          options={orders.data?.map(order => ({ value: order.id, label: `${order.code} · ${order.productName}` }))} />
        <Tag>{active.lineName}</Tag>
      </div>
      <Failure error={progress.error || route.error || bundles.error} />
      <div className="stats">
        <Card><Statistic title="Sản lượng đạt" value={progress.data?.finishedQuantity ?? 0}
          suffix={`/ ${active.quantity}`} /></Card>
        <Card><Statistic title="Hoàn thành" value={perc} precision={1} suffix="%" />
          <Progress percent={Math.min(100, perc)} showInfo={false} /></Card>
        <Card><Statistic title="Hạn giao" value={active.dueDate} />
          {progress.data?.atRisk && <Tag color="orange">Có nguy cơ trễ</Tag>}</Card>
      </div>
      <Card title="Công đoạn"><Table rowKey="id" size="small" pagination={false} dataSource={route.data}
        columns={[
          { title: 'Công đoạn', render: (_, item) => `${item.sequence}. ${item.name}` },
          { title: 'SAM', dataIndex: 'samMinutes' },
          { title: 'Tiến độ', render: (_, item) => <Progress percent={Math.min(100,
            Number((progress.data?.percentageByOperation[item.sequence] ?? 0).toFixed(1)))} /> },
        ]} /></Card>
      <Card title="Mã QR theo bó"><div className="qr-list">{bundles.data?.map(bundle =>
        <div key={bundle.id}><QRCodeSVG value={bundle.qrCode} size={96} marginSize={2} /><strong>{bundle.qrCode}</strong>
          <span>{quantity.format(bundle.quantity)} sản phẩm</span></div>)}</div></Card>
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
    mutationFn: () => api<BundleLookup>(`/api/production/bundles/by-qr/${encodeURIComponent(qr.trim())}`, token),
    onSuccess: () => {
      setEditing(null);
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
      <form className="toolbar" onSubmit={(event) => { event.preventDefault(); if (qr.trim()) lookup.mutate(); }}>
        <label htmlFor="bundle-qr">Mã QR bó</label>
        <Input id="bundle-qr" value={qr} onChange={(event) => setQr(event.target.value)} />
        <Button htmlType="submit" loading={lookup.isPending}>Tìm bó</Button>
      </form>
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
            {fields.map(({ key, name }) => <div className="toolbar" key={key}>
              <Form.Item label="Mã lỗi" name={[name, 'defectCode']} rules={[{ required: true }]}><Input maxLength={60} /></Form.Item>
              <Form.Item label="Số lỗi" name={[name, 'quantity']} rules={[{ required: true }]}><InputNumber min={1} precision={0} /></Form.Item>
              <Button onClick={() => remove(name)}>Bỏ mã lỗi</Button>
            </div>)}
            <Space wrap><Button onClick={() => add({ quantity: 1 })}>Thêm mã lỗi</Button>
              <Button htmlType="submit" type="primary" loading={save.isPending}>{editing ? 'Lưu chỉnh sửa' : 'Ghi sản lượng'}</Button></Space>
          </>}</Form.List>
        </Form>
        <Failure error={save.error} />
        {save.data && <Alert type="success" showIcon message={`Đã lưu sản lượng #${save.data.id}`} />}
      </div>}
    </Card>
  </div>;
}
