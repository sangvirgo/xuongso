import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';

// Assigned by position in the line list, so filtering never repaints a line.
export const seriesColors = ['#3b62c4', '#c8641e', '#12876f'];

export type Series = { name: string; color: string; values: Array<number | null> };

function useSize() {
  const host = useRef<HTMLDivElement>(null);
  const [size, setSize] = useState({ width: 0, height: 0 });
  useEffect(() => {
    if (!host.current) return;
    const observer = new ResizeObserver(([entry]) => setSize({ width: entry.contentRect.width, height: entry.contentRect.height }));
    observer.observe(host.current);
    return () => observer.disconnect();
  }, []);
  return [host, size] as const;
}

export function LineChart({ labels, series, format, label }: {
  labels: string[]; series: Series[]; format: (value: number) => string; label: string;
}) {
  const [host, { width, height }] = useSize();
  const [active, setActive] = useState<number>();
  const box = { left: 44, right: 20, top: 12, bottom: 28 };
  const plotWidth = Math.max(0, width - box.left - box.right);
  const plotHeight = height - box.top - box.bottom;
  const highest = Math.max(0, ...series.flatMap(line => line.values.map(value => value ?? 0)));
  const step = [5, 10, 20, 25, 50, 100, 200, 500].find(size => highest / size <= 5) ?? 1000;
  const top = Math.max(step, Math.ceil(highest / step) * step);
  const x = (index: number) => box.left + (labels.length > 1 ? plotWidth * index / (labels.length - 1) : plotWidth / 2);
  const y = (value: number) => box.top + plotHeight * (1 - value / top);
  const every = Math.max(1, Math.ceil(labels.length * 52 / Math.max(plotWidth, 1)));
  const path = (values: Series['values']) => values.reduce((line, value, index) => value === null ? line
    : `${line}${index === 0 || values[index - 1] === null ? 'M' : 'L'}${x(index).toFixed(1)} ${y(value).toFixed(1)}`, '');

  function track(event: PointerEvent<SVGSVGElement>) {
    if (!plotWidth) return;
    const offset = event.clientX - event.currentTarget.getBoundingClientRect().left - box.left;
    setActive(Math.max(0, Math.min(labels.length - 1, Math.round(offset / plotWidth * (labels.length - 1)))));
  }

  function move(event: KeyboardEvent) {
    const change = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
    if (!change) return;
    event.preventDefault();
    setActive(Math.max(0, Math.min(labels.length - 1, (active ?? labels.length) + change)));
  }

  return <div className="line-chart">
    {series.length > 1 && <ul className="chart-legend">{series.map(line =>
      <li key={line.name}><i style={{ background: line.color }} />{line.name}</li>)}</ul>}
    <div className="chart-plot" ref={host}>
    {width > 0 && <svg width={width} height={height} role="img" aria-label={label} tabIndex={0}
      onPointerMove={track} onPointerLeave={() => setActive(undefined)} onKeyDown={move} onBlur={() => setActive(undefined)}>
      {Array.from({ length: Math.round(top / step) + 1 }, (_, index) => index * step).map(tick => <g key={tick}>
        <line className="chart-grid" x1={box.left} x2={width - box.right} y1={y(tick)} y2={y(tick)} />
        <text className="chart-tick" x={box.left - 8} y={y(tick) + 4} textAnchor="end">{format(tick)}</text>
      </g>)}
      {labels.map((text, index) => (labels.length - 1 - index) % every === 0 &&
        <text className="chart-tick" key={text} x={x(index)} y={height - 8} textAnchor="middle">{text}</text>)}
      {active !== undefined && <line className="chart-cursor" x1={x(active)} x2={x(active)} y1={box.top} y2={box.top + plotHeight} />}
      {series.map(line => <g key={line.name}>
        <path d={path(line.values)} fill="none" stroke={line.color} strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />
        {line.values.map((value, index) => value !== null && (index === active || index === line.values.length - 1) &&
          <circle className="chart-dot" key={index} cx={x(index)} cy={y(value)} r={5} fill={line.color} />)}
      </g>)}
    </svg>}
    {active !== undefined && <div className="chart-tooltip" role="status"
      style={x(active) > width / 2 ? { right: width - x(active) + 12 } : { left: x(active) + 12 }}>
      <span>{labels[active]}</span>
      {series.map(line => <div key={line.name}><i style={{ background: line.color }} />
        <strong>{line.values[active] === null ? '—' : format(line.values[active])}</strong>{line.name}</div>)}
    </div>}
    </div>
  </div>;
}

export function BarList({ rows }: { rows: Array<{ name: string; value: number; detail: string }> }) {
  const largest = Math.max(1, ...rows.map(row => row.value));
  return <ol className="bar-list">{rows.map(row =>
    <li key={row.name} title={`${row.name}: ${row.detail}`}>
      <span>{row.name}</span>
      <div><i style={{ width: `${100 * row.value / largest}%` }} /><strong>{row.value.toLocaleString('vi-VN')}</strong></div>
    </li>)}</ol>;
}
