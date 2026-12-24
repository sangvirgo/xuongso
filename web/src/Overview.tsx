import { useCallback, useEffect, useRef, useState } from 'react';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { FullscreenExitOutlined, FullscreenOutlined } from '@ant-design/icons';
import { Button, Segmented } from 'antd';
import { api, dateLabel, quantity, type Session } from './api';
import { BarList, LineChart, seriesColors } from './charts';
import { useLiveLines } from './live';
import { statuses } from './order-board';
import type { OverviewDay, OverviewOrder, OverviewReport } from './types';
import { EmptyResult, Load } from './ui';

const percent = (value: number) => `${quantity.format(value)}%`;
const sum = (rows: OverviewDay[], pick: (row: OverviewDay) => number) => rows.reduce((total, row) => total + pick(row), 0);

function summarize(rows: OverviewDay[]) {
  const good = sum(rows, row => row.goodQuantity);
  const defects = sum(rows, row => row.defectQuantity);
  return { finished: sum(rows, row => row.finishedQuantity), defects,
    defectRate: good + defects ? 100 * defects / (good + defects) : 0 };
}

function Tile({ title, value, note, tone }: { title: string; value: string; note: string; tone?: 'risk' }) {
  return <div className="tile"><span>{title}</span><strong>{value}</strong>
    <small className={tone === 'risk' ? 'state-risk' : undefined}>{note}</small></div>;
}

function OrderRow({ order }: { order: OverviewOrder }) {
  const status = statuses[order.status];
  const done = Math.min(100, 100 * order.finishedQuantity / order.quantity);
  return <li>
    <div className="order-line"><strong>{order.code}</strong>
      <span className={`order-state state-${status.tone}`}>{status.title}</span></div>
    <div className="seam-meter" role="progressbar" aria-label={order.code} aria-valuemin={0} aria-valuemax={100}
      aria-valuenow={Math.round(done)}><span style={{ width: `${done}%` }} /></div>
    <small>{quantity.format(order.finishedQuantity)} / {quantity.format(order.quantity)} sản phẩm, giao {dateLabel(order.dueDate)}</small>
    {order.status !== 'Completed' && <small>Đang làm {quantity.format(order.dailyPace)}/ngày, cần {quantity.format(order.requiredPace)}/ngày</small>}
  </li>;
}

export function Overview({ session }: { session: Session }) {
  const qc = useQueryClient();
  const [days, setDays] = useState(10);
  const board = useRef<HTMLDivElement>(null);
  const [fullscreen, setFullscreen] = useState(false);
  const report = useQuery({
    queryKey: ['overview', days], placeholderData: keepPreviousData, refetchInterval: 60_000,
    queryFn: () => api<OverviewReport>(`/api/reports/overview?days=${days}`, session.accessToken),
  });
  const refresh = useCallback(() => void qc.invalidateQueries({ queryKey: ['overview'] }), [qc]);
  const live = useLiveLines(session.accessToken, report.data?.lines.map(line => line.id) ?? [], refresh);
  useEffect(() => {
    const update = () => setFullscreen(document.fullscreenElement === board.current);
    document.addEventListener('fullscreenchange', update);
    return () => document.removeEventListener('fullscreenchange', update);
  }, []);

  const data = report.data;
  const dates = [...new Set(data?.days.map(day => day.date))].sort();
  const today = summarize(data?.days.filter(day => day.date === data.date) ?? []);
  const previousDate = dates.filter(date => date !== data?.date).at(-1);
  const previous = summarize(data?.days.filter(day => day.date === previousDate) ?? []);
  const risky = data?.orders.filter(order => order.status === 'AtRisk') ?? [];
  const running = data?.orders.filter(order => order.status !== 'Completed') ?? [];
  const series = (pick: (day: OverviewDay) => number | null) => data?.lines.map((line, index) => ({
    name: line.name, color: seriesColors[index % seriesColors.length],
    values: dates.map(date => {
      const day = data.days.find(item => item.lineId === line.id && item.date === date);
      return day ? pick(day) : null;
    }),
  })).filter(line => line.values.some(value => value !== null)).slice(0, seriesColors.length) ?? [];
  const labels = dates.map(date => dateLabel(date).slice(0, 5));
  const finishedSeries = series(day => day.finishedQuantity);
  const efficiencySeries = series(day => day.efficiency === null ? null : Math.round(day.efficiency * 1000) / 10);

  return <div className="stack overview" ref={board}>
    <header className="section-heading">
      <div><h1>Tổng quan xưởng</h1><p>{data ? `Ngày ${dateLabel(data.date)}` : 'Sản lượng, tiến độ và chất lượng'}</p></div>
      <div className="board-actions">
        <span className={live ? 'live-status connected' : 'live-status'} role="status">
          {live ? 'Đang kết nối trực tiếp' : 'Chưa kết nối trực tiếp'}</span>
        <Segmented value={days} onChange={setDays} options={[{ value: 7, label: '7 ngày' }, { value: 10, label: '10 ngày' }, { value: 30, label: '30 ngày' }]} />
        <Button icon={fullscreen ? <FullscreenExitOutlined /> : <FullscreenOutlined />}
          onClick={() => void (fullscreen ? document.exitFullscreen() : board.current?.requestFullscreen())}>
          {fullscreen ? 'Thu nhỏ' : 'Toàn màn hình'}</Button>
      </div>
    </header>
    <Load pending={report.isPending} error={report.error} />
    {data && <>
      <div className="tiles">
        <Tile title="Thành phẩm hôm nay" value={quantity.format(today.finished)}
          note={previousDate ? `${dateLabel(previousDate).slice(0, 5)}: ${quantity.format(previous.finished)}` : 'Chưa có ngày trước'} />
        <Tile title="Tỷ lệ lỗi hôm nay" value={percent(today.defectRate)} note={`${quantity.format(today.defects)} lỗi ở mọi công đoạn`} />
        <Tile title="Lệnh đang chạy" value={quantity.format(running.length)} note={`${data.orders.length} lệnh trong hệ thống`} />
        <Tile title="Nguy cơ trễ" value={quantity.format(risky.length)} tone={risky.length ? 'risk' : undefined}
          note={risky.length ? risky.map(order => order.code).join(', ') : 'Các lệnh đều kịp hạn'} />
      </div>
      <div className="overview-grid">
        <section className="board-panel"><header><h2>Thành phẩm mỗi ngày</h2><span>sản phẩm</span></header>
          {labels.length ? <LineChart labels={labels} series={finishedSeries} format={value => quantity.format(value)}
            label="Thành phẩm mỗi ngày theo chuyền" /> : <EmptyResult />}</section>
        <section className="board-panel"><header><h2>Lệnh sản xuất</h2><span>{data.orders.length} lệnh</span></header>
          <ul className="order-list">{data.orders.map(order => <OrderRow key={order.id} order={order} />)}</ul></section>
        <section className="board-panel"><header><h2>Hiệu suất chuyền</h2><span>cập nhật mỗi 5 phút</span></header>
          {efficiencySeries.length ? <LineChart labels={labels} series={efficiencySeries} format={percent}
            label="Hiệu suất chuyền theo ngày" /> : <EmptyResult label="Chưa có giờ làm việc" />}</section>
        <section className="board-panel"><header><h2>Lỗi thường gặp</h2><span>{days} ngày</span></header>
          {data.defects.length ? <BarList rows={data.defects.slice(0, 6).map(defect => ({ name: defect.defectCode,
            value: defect.quantity, detail: `${quantity.format(defect.quantity)} lỗi, tích lũy ${percent(defect.cumulativePercent)}` }))} />
            : <EmptyResult label="Chưa ghi nhận lỗi" />}</section>
        <section className="board-panel overview-wide"><header><h2>Sản lượng vừa ghi</h2><span>8 dòng mới nhất</span></header>
          <ul className="activity-list">{data.activity.map(entry => <li key={entry.id}>
            <time dateTime={entry.recordedAt}>{new Date(entry.recordedAt).toLocaleTimeString('vi-VN',
              { hour: '2-digit', minute: '2-digit', second: '2-digit', timeZone: 'Asia/Ho_Chi_Minh' })}</time>
            <strong>{entry.operationName}</strong>
            <span>{entry.workerName}, {entry.lineName}</span><span>{entry.orderCode}</span>
            <b>{entry.goodQuantity > 0 ? '+' : ''}{quantity.format(entry.goodQuantity)} đạt</b>
            <span className={entry.defectQuantity ? 'state-risk' : 'muted'}>{quantity.format(entry.defectQuantity)} lỗi</span>
          </li>)}</ul></section>
      </div>
    </>}
  </div>;
}
