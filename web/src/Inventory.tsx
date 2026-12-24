import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Card, Form, InputNumber, Select, Table, Tag } from 'antd';
import { api, json, quantity, type Session } from './api';
import type { Issue, Material, Order } from './types';
import { Failure } from './ui';

const statusText: Record<string, string> = {
  Draft: 'Nháp', Pending: 'Chờ duyệt', Approved: 'Đã duyệt', Rejected: 'Từ chối',
};

export function Inventory({ session }: { session: Session }) {
  const token = session.accessToken;
  const qc = useQueryClient();
  const materials = useQuery({ queryKey: ['materials'], queryFn: () => api<Material[]>('/api/inventory/materials', token) });
  const orders = useQuery({ queryKey: ['orders'], queryFn: () => api<Order[]>('/api/production/orders', token) });
  const issues = useQuery({ queryKey: ['issues'], queryFn: () => api<Issue[]>('/api/inventory/issues', token) });
  const refresh = () => {
    void qc.invalidateQueries({ queryKey: ['issues'] });
    void qc.invalidateQueries({ queryKey: ['materials'] });
  };
  const issue = useMutation({
    mutationFn: (input: { workOrderId: number; materialId: number; quantity: number }) =>
      api<Issue>('/api/inventory/issues', token, json('POST', input)),
    onSuccess: refresh,
  });
  const approve = useMutation({
    mutationFn: (id: number) => api<Issue>(`/api/inventory/issues/${id}/approve`, token, json('POST')),
    onSuccess: refresh,
  });
  return <div className="stack">
    <div className="section-heading"><div><h1>Kho vật tư</h1><p>Theo dõi tồn và duyệt phiếu xuất vượt định mức.</p></div></div>
    <Failure error={materials.error || orders.error || issues.error || issue.error || approve.error} />
    {session.permissions.includes('inventory.issue') && <Card title="Lập phiếu xuất" className="form-card">
      <Form layout="vertical" onFinish={(values) => issue.mutate(values)}>
        <Form.Item label="Lệnh sản xuất" name="workOrderId" rules={[{ required: true }]}>
          <Select options={orders.data?.map(order => ({ value: order.id, label: order.code }))} /></Form.Item>
        <Form.Item label="Vật tư" name="materialId" rules={[{ required: true }]}>
          <Select options={materials.data?.map(material => ({ value: material.id, label: material.name }))} /></Form.Item>
        <Form.Item label="Số lượng xuất" name="quantity" rules={[{ required: true }]}>
          <InputNumber min={0.0001} precision={4} /></Form.Item>
        <Button htmlType="submit" type="primary" loading={issue.isPending}>Lập phiếu xuất</Button>
      </Form>
      {issue.data && <Alert className="result" type={issue.data.status === 'Pending' ? 'warning' : 'success'}
        message={`Phiếu #${issue.data.id} · ${statusText[issue.data.status] ?? issue.data.status}`} />}
    </Card>}
    <Card title="Phiếu xuất kho"><Table rowKey="id" loading={issues.isPending} dataSource={issues.data} scroll={{ x: 640 }} pagination={{ hideOnSinglePage: true }}
      columns={[
        { title: 'Phiếu', render: (_, row) => `#${row.id}` },
        { title: 'Lệnh', render: (_, row) => orders.data?.find(order => order.id === row.workOrderId)?.code ?? row.workOrderId },
        { title: 'Vật tư', render: (_, row) => materials.data?.find(material => material.id === row.materialId)?.name ?? row.materialId },
        { title: 'Số lượng', render: (_, row) => quantity.format(row.quantity) },
        { title: 'Trạng thái', render: (_, row) => <Tag color={row.status === 'Pending' ? 'orange' : 'green'}>{statusText[row.status] ?? row.status}</Tag> },
        { title: 'Thao tác', render: (_, row) => row.status === 'Pending' && session.permissions.includes('inventory.approve-overissue') &&
          <Button loading={approve.isPending && approve.variables === row.id} onClick={() => approve.mutate(row.id)}>Duyệt phiếu #{row.id}</Button> },
      ]} /></Card>
    <Card title="Tồn kho"><Table rowKey="id" size="small" dataSource={materials.data}
      loading={materials.isPending} scroll={{ x: 430 }} pagination={false} columns={[
        { title: 'Mã', dataIndex: 'code' }, { title: 'Vật tư', dataIndex: 'name' },
        { title: 'Tồn hiện tại', render: (_, item) => `${quantity.format(item.onHand)} ${item.unit}` },
      ]} /></Card>
  </div>;
}
