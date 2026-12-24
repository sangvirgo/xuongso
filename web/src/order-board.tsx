import { CalendarOutlined, CheckOutlined } from '@ant-design/icons';
import { Button, Empty, Table } from 'antd';
import { QRCodeSVG } from 'qrcode.react';
import { quantity } from './api';
import type { Bundle, Order, OrderProgress, RouteStep } from './types';

function dateLabel(day: string) {
  return day.split('-').reverse().join('/');
}

function remaining(order: Order, today: string) {
  const asUtc = (date: string) => Date.parse(date + 'T00:00:00Z');
  const days = Math.round((asUtc(order.dueDate) - asUtc(today)) / 86_400_000);
  if (days < 0) return `Trễ ${quantity.format(-days)} ngày`;
  return days === 0 ? 'Giao hôm nay' : `Còn ${quantity.format(days)} ngày`;
}

const statuses: Record<string, { title: string; tone: string }> = {
  AtRisk: { title: 'Có nguy cơ trễ', tone: 'risk' },
  Completed: { title: 'Đã hoàn thành', tone: 'done' },
  InProgress: { title: 'Đang sản xuất', tone: 'active' },
  New: { title: 'Mới tạo', tone: 'new' },
};

export function OrderStatus({ order, progress, today }: { order: Order; progress?: OrderProgress; today: string }) {
  const state = progress && progress.finishedQuantity >= order.quantity ? 'Completed'
    : order.dueDate < today && order.status !== 'Completed' ? 'Overdue'
      : progress?.atRisk && order.status !== 'New' ? 'AtRisk' : order.status;
  const status = state === 'Overdue' ? { title: 'Quá hạn', tone: 'risk' } : statuses[state];
  if (!status) return null;
  return <span className={'order-state state-' + status.tone}>{status.title}</span>;
}

export function OrderTicket({ order, progress, operations, today }: {
  order: Order; progress?: OrderProgress; operations: RouteStep[]; today: string;
}) {
  const finished = progress?.finishedQuantity;
  const percent = progress?.completionPercentage;
  return <section className="order-ticket" aria-labelledby="active-order">
    <div className="ticket-main">
      <header className="ticket-heading">
        <div><span className="order-code">{order.code}</span><h2 id="active-order">{order.productName}</h2></div>
        <OrderStatus order={order} progress={progress} today={today} />
      </header>
      <div className="ticket-count">
        <strong>{finished === undefined ? '…' : quantity.format(finished)}</strong>
        <span>/ {quantity.format(order.quantity)} sản phẩm đạt</span>
      </div>
      {operations.length > 0 && <div className="stitch-track" aria-hidden="true">
        {operations.map(step => {
          const stepPercent = Math.max(0, Math.min(100, progress?.percentageByOperation[step.sequence] ?? 0));
          return <span key={step.id} title={`${step.name} (${quantity.format(stepPercent)}%)`}>
            <i style={{ width: stepPercent + '%' }} />
          </span>;
        })}
      </div>}
      <p className="ticket-caption">Sản lượng đạt ở công đoạn cuối
        {percent !== undefined && <strong>{quantity.format(percent)}%</strong>}
      </p>
    </div>
    <dl className="ticket-details">
      <div><dt>Chuyền sản xuất</dt><dd>{order.lineName}</dd></div>
      <div><dt><CalendarOutlined /> Hạn giao</dt>
        <dd>{dateLabel(order.dueDate)}</dd>
        {order.status !== 'Completed' && <dd className={order.dueDate < today ? 'text-risk' : 'text-muted'}>
          {remaining(order, today)}</dd>}
      </div>
    </dl>
  </section>;
}

export function OrderQueue({ orders, selectedId, choose, today }: {
  orders: Order[]; selectedId: number; choose: (id: number) => void; today: string;
}) {
  const ranked = [...orders].sort((left, right) => {
    const priority = (order: Order) => order.status === 'Completed' ? 2
      : order.status === 'AtRisk' || order.dueDate <= today ? 0 : 1;
    return priority(left) - priority(right) || left.dueDate.localeCompare(right.dueDate) || left.id - right.id;
  }).slice(0, 6);

  return <section className="board-panel queue-panel" aria-labelledby="queue-title">
    <header><h2 id="queue-title">Lịch giao</h2></header>
    <ol className="queue-list">{ranked.map(order =>
      <li key={order.id}>
        <button type="button" aria-pressed={order.id === selectedId} onClick={() => choose(order.id)}>
          <span><strong>{order.code}</strong><small>{order.productName} / {order.lineName}</small></span>
          <span><time dateTime={order.dueDate}>{dateLabel(order.dueDate).slice(0, 5)}</time>
            <OrderStatus order={order} today={today} /></span>
        </button>
      </li>
    )}</ol>
  </section>;
}

export function OperationTable({ operations, progress, loading }: {
  operations: RouteStep[]; progress?: OrderProgress; loading: boolean;
}) {
  return <section className="board-panel" aria-labelledby="route-title">
    <header><h2 id="route-title">Công đoạn</h2><span>{operations.length} bước</span></header>
    <Table<RouteStep> size="small" rowKey="id" pagination={false} loading={loading} dataSource={operations}
      columns={[
        { title: 'Thứ tự', dataIndex: 'sequence', width: 72, align: 'center' },
        { title: 'Công đoạn', render: (_, step) => <span aria-label={`${step.sequence}. ${step.name}`}>{step.name}</span> },
        { title: 'SAM', render: (_, step) => quantity.format(step.samMinutes), align: 'right', width: 70 },
        { title: 'Tiến độ', width: '35%', render: (_, step) => {
          const percent = progress?.percentageByOperation[step.sequence] ?? 0;
          const bar = Math.max(0, Math.min(100, Number(percent.toFixed(1))));
          return <div className="operation-progress">
            <div className="seam-meter" role="progressbar" aria-label={step.name} aria-valuemin={0}
              aria-valuemax={100} aria-valuenow={bar}><span style={{ width: bar + '%' }} /></div>
            <span>{bar >= 100 && <CheckOutlined aria-hidden="true" />} {quantity.format(percent)}%</span>
          </div>;
        } },
      ]}
      locale={{ emptyText: 'Chưa có công đoạn' }}
      scroll={{ x: 430 }}
    />
  </section>;
}

export function BundleLabels({ bundles, loading }: { bundles: Bundle[]; loading: boolean }) {
  return <section className="board-panel bundle-panel" aria-labelledby="bundle-title">
    <header><h2 id="bundle-title">Tem bó</h2>
      {bundles.length > 0 && <Button onClick={() => window.print()}>In tem</Button>}
    </header>
    {bundles.length === 0 && !loading && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Chưa có bó" />}
    <div className="qr-list">{bundles.map(bundle =>
      <div className="bundle-label" key={bundle.id}>
        <QRCodeSVG value={bundle.qrCode} size={80} marginSize={2} title={`Mã QR bó ${bundle.number}`} />
        <div><span>Bó {bundle.number}</span><strong>{bundle.qrCode}</strong>
          <small>{quantity.format(bundle.quantity)} sản phẩm</small></div>
      </div>)}</div>
  </section>;
}
