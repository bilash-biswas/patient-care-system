import { describe, expect, it } from 'vitest';
import { clampZoomPercent, collectWorkstationSystemInfo } from '../ipc-handlers';

describe('Desktop IPC helpers', () => {
  it('clamps desktop zoom percentage safely between 80% and 130%', () => {
    expect(clampZoomPercent(50)).toBe(80);
    expect(clampZoomPercent(100)).toBe(100);
    expect(clampZoomPercent(180)).toBe(130);
    expect(clampZoomPercent(Number.NaN)).toBe(100);
  });

  it('collects live workstation hardware telemetry cleanly', () => {
    const info = collectWorkstationSystemInfo(2, 'http://127.0.0.1:41234');
    expect(info.hostname.length).toBeGreaterThan(0);
    expect(info.cpuCores).toBeGreaterThanOrEqual(1);
    expect(info.totalMemoryGb).toBeGreaterThan(0);
    expect(info.openPopoutCount).toBe(2);
    expect(info.rendererOrigin).toBe('http://127.0.0.1:41234');
  });
});
