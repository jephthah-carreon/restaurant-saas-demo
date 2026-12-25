import type { ReactNode } from 'react';
import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  ReferenceLine,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
  type TooltipContentProps,
} from 'recharts';

export interface Column {
  id: string;
  /** What stands under it, when there is room. */
  tick: string;
  value: number;
  /** Drawn lighter, for a step that isn't complete. */
  isPartial: boolean;
  /** What pointing at it shows. */
  readout: ReactNode;
}

/**
 * One value for each step of time, as columns. The arrow keys walk through them once the chart has the focus. It fills its
 * parent. Give the same numbers as a table too. The library is large: import this lazily.
 */
export default function ColumnChart({
  label,
  columns,
  formatValue,
}: {
  label: string;
  columns: readonly Column[];
  /** Writes a value in as little room as the axis has. */
  formatValue: (value: number) => string;
}) {
  const ticks = new Map(columns.map(({ id, tick }) => [id, tick]));
  return (
    <ResponsiveContainer width="100%" height="100%">
      <BarChart
        data={[...columns]}
        title={label}
        margin={{ top: 8, right: 8, bottom: 0, left: 0 }}
        barCategoryGap={2}
      >
        <CartesianGrid vertical={false} stroke="var(--color-border)" />
        <XAxis
          dataKey="id"
          tickFormatter={(id: string) => ticks.get(id) ?? ''}
          tickLine={false}
          axisLine={false}
          minTickGap={16}
          tick={axisText}
        />
        <YAxis
          width={56}
          tickFormatter={formatValue}
          tickLine={false}
          axisLine={false}
          tick={axisText}
        />
        <Tooltip
          content={Readout}
          cursor={{ fill: 'var(--color-muted)' }}
          isAnimationActive={false}
        />
        <Bar dataKey="value" maxBarSize={24} radius={[4, 4, 0, 0]} isAnimationActive={false}>
          {columns.map(({ id, isPartial }) => (
            <Cell key={id} fill="var(--color-chart)" fillOpacity={isPartial ? 0.5 : 1} />
          ))}
        </Bar>
        <ReferenceLine y={0} stroke="var(--color-ring)" />
      </BarChart>
    </ResponsiveContainer>
  );
}

const axisText = { fill: 'var(--color-muted-foreground)', fontSize: 12 };

function Readout({ active, payload }: TooltipContentProps) {
  const column = payload[0]?.payload as Column | undefined;
  return active && column ? (
    <div className="border-border bg-background rounded-md border px-3 py-2 text-sm shadow-sm">
      {column.readout}
    </div>
  ) : null;
}
