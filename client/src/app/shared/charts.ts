import { Chart, Plugin } from 'chart.js';

export function setupChartDefaults(): void {
  Chart.defaults.font.family = '"Segoe UI", Arial, sans-serif';
  Chart.defaults.color = '#77756e';
  Chart.defaults.maintainAspectRatio = false;
}

/** Vertical line at the year's pace (x axis in percent). */
export function pacePlugin(pacePercent: () => number): Plugin {
  return {
    id: 'pace',
    afterDatasetsDraw(chart) {
      const x = chart.scales['x'].getPixelForValue(pacePercent());
      const a = chart.chartArea;
      const ctx = chart.ctx;
      ctx.save();
      ctx.strokeStyle = '#444';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(x, a.top);
      ctx.lineTo(x, a.bottom);
      ctx.stroke();
      ctx.fillStyle = '#444';
      ctx.font = '11px sans-serif';
      ctx.textAlign = 'center';
      ctx.fillText('קצב השנה', x, a.top - 4);
      ctx.restore();
    },
  };
}

export const legendBottom = { position: 'bottom' as const, rtl: true, labels: { boxWidth: 12 } };
