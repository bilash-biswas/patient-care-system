import { describe, expect, it, vi } from 'vitest';
import type { AxiosAdapter, InternalAxiosRequestConfig } from 'axios';
import api, { appointmentApi, erpV1Api } from '@/core/api';

function captureWithFakeAdapter() {
  const captured: InternalAxiosRequestConfig[] = [];
  const adapter: AxiosAdapter = async (config) => {
    captured.push(config);
    return {
      data: { success: true, data: {} },
      status: 200,
      statusText: 'OK',
      headers: {},
      config,
    };
  };
  api.defaults.adapter = adapter;
  return captured;
}

describe('Web API Client & ERP v1 Wire Contracts', () => {
  it('injects Authorization Bearer token and X-Branch-Id from localStorage', async () => {
    localStorage.setItem('token', 'jwt-test-token');
    localStorage.setItem('activeBranchId', 'branch-main-001');
    const captured = captureWithFakeAdapter();

    await erpV1Api.getBranches();

    expect(captured).toHaveLength(1);
    expect(captured[0].url).toBe('/v1/branches');
    expect(captured[0].headers?.Authorization).toBe('Bearer jwt-test-token');
    expect(captured[0].headers?.['X-Branch-Id']).toBe('branch-main-001');
  });

  it('sends PUT with JSON string body for appointmentApi.updateStatus', async () => {
    const captured = captureWithFakeAdapter();

    await appointmentApi.updateStatus('appt-42', 'Completed');

    expect(captured).toHaveLength(1);
    expect(captured[0].method).toBe('put');
    expect(captured[0].url).toBe('/Appointments/appt-42/status');
    expect(captured[0].data).toBe('"Completed"');
  });

  it('forwards Idempotency-Key header on financial and inventory mutations', async () => {
    const captured = captureWithFakeAdapter();

    await erpV1Api.collectInvoicePayment('inv-1', { amount: 50, paymentMethod: 'CASH' }, 'PAY-KEY-1');
    await erpV1Api.refundInvoicePayment('inv-1', { amount: 10, paymentMethod: 'CASH' }, 'RFD-KEY-2');
    await erpV1Api.dispenseMedications({ patientId: 'p-1', lines: [] }, 'DSP-KEY-3');
    await erpV1Api.postGlJournal({ description: 'Adj', lines: [] }, 'GL-KEY-4');
    await erpV1Api.postGoodsReceiptNote('po-1', { lines: [] }, 'GRN-KEY-5');

    expect(captured.map((r) => r.headers?.['Idempotency-Key'])).toEqual([
      'PAY-KEY-1',
      'RFD-KEY-2',
      'DSP-KEY-3',
      'GL-KEY-4',
      'GRN-KEY-5',
    ]);
  });

  it('targets FHIR R4 $everything on API origin with application/fhir+json Accept header', async () => {
    const captured = captureWithFakeAdapter();

    await erpV1Api.getFhirPatientEverything('pat-99');

    expect(captured).toHaveLength(1);
    expect(captured[0].url).toContain('/fhir/r4/Patient/pat-99/$everything');
    expect(captured[0].url).not.toContain('/api/fhir/r4');
    expect(captured[0].headers?.Accept).toBe('application/fhir+json');
  });

  it('exposes clean PDF blob requests for clinical, lab, radiology, IPD and billing documents', async () => {
    const captured = captureWithFakeAdapter();

    await erpV1Api.downloadInvoicePdf('inv-1');
    await erpV1Api.downloadPrescriptionPdf('rx-1');
    await erpV1Api.downloadLabReportPdf('lab-1');
    await erpV1Api.downloadRadiologyReportPdf('rad-1');
    await erpV1Api.downloadDischargeSummaryPdf('adm-1');

    expect(captured.every((r) => r.responseType === 'blob')).toBe(true);
    expect(captured.map((r) => r.url)).toEqual([
      '/v1/billing/invoices/inv-1/pdf',
      '/v1/clinical/prescriptions/rx-1/pdf',
      '/v1/lab/orders/lab-1/report.pdf',
      '/v1/radiology/orders/rad-1/report.pdf',
      '/v1/ipd/admissions/adm-1/discharge-summary.pdf',
    ]);
    vi.restoreAllMocks();
  });
});
