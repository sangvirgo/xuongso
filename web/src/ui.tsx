import { Alert, Empty, Spin } from 'antd';
import { messageOf } from './api';

export function Failure({ error }: { error: unknown }) {
  return error ? <Alert type="error" showIcon message={messageOf(error)} /> : null;
}

export function Load({ pending, error }: { pending: boolean; error: unknown }) {
  if (error) return <Failure error={error} />;
  if (pending) return <div className="loading"><Spin /></div>;
  return null;
}

export function EmptyResult({ label = 'Chưa có dữ liệu' }: { label?: string }) {
  return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={label} />;
}
