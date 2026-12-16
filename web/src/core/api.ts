import axios from 'axios';
import { getRuntimeApiBaseUrl, getRuntimeApiOrigin } from '@/core/desktop';

const api = axios.create({
  baseURL: getRuntimeApiBaseUrl(),
  headers: {
    'Content-Type': 'application/json',
  },
});

// Request Interceptor
api.interceptors.request.use(
  (config) => {
    if (typeof window !== 'undefined') {
      config.baseURL = getRuntimeApiBaseUrl();
      const token = localStorage.getItem('token');
      if (token) {
        config.headers.Authorization = `Bearer ${token}`;
      }
      const activeBranchId = localStorage.getItem('activeBranchId');
      if (activeBranchId) {
        config.headers['X-Branch-Id'] = activeBranchId;
      }
    }
    return config;
  },
  (error) => Promise.reject(error)
);

// Response Interceptor with automatic refresh-token retry
let isRefreshing = false;
let pendingRequests: Array<(token: string | null) => void> = [];

const resolvePending = (token: string | null) => {
  pendingRequests.forEach((cb) => cb(token));
  pendingRequests = [];
};

api.interceptors.response.use(
  (response) => response,
  async (error) => {
    const originalRequest = error.config;
    const isAuthRoute = originalRequest?.url?.toLowerCase().includes('/auth/');

    if (error.response?.status === 401 && !originalRequest?._retry && !isAuthRoute && typeof window !== 'undefined') {
      const currentToken = localStorage.getItem('token');
      const currentRefresh = localStorage.getItem('refreshToken');

      if (currentToken && currentRefresh) {
        if (isRefreshing) {
          return new Promise((resolve, reject) => {
            pendingRequests.push((newToken) => {
              if (!newToken) {
                reject(error);
                return;
              }
              originalRequest.headers.Authorization = `Bearer ${newToken}`;
              resolve(api(originalRequest));
            });
          });
        }

        originalRequest._retry = true;
        isRefreshing = true;

        try {
          const refreshRes = await axios.post(`${getRuntimeApiBaseUrl()}/Auth/refresh-token`, {
            token: currentToken,
            refreshToken: currentRefresh,
          });
          const data = refreshRes.data?.data;
          if (data?.token && data?.refreshToken) {
            localStorage.setItem('token', data.token);
            localStorage.setItem('refreshToken', data.refreshToken);
            resolvePending(data.token);
            originalRequest.headers.Authorization = `Bearer ${data.token}`;
            return api(originalRequest);
          }
        } catch {
          resolvePending(null);
        } finally {
          isRefreshing = false;
        }
      }

      localStorage.removeItem('token');
      localStorage.removeItem('refreshToken');
      localStorage.removeItem('user');
      if (window.location.pathname !== '/login') {
        window.location.href = '/login';
      }
    }
    return Promise.reject(error);
  }
);

// API Helper Methods

export const authApi = {
  register: (data: any) => api.post('/Auth/register', data),
  login: (data: any) => api.post('/Auth/login', data),
  refreshToken: (data: any) => api.post('/Auth/refresh-token', data),
  revokeToken: (data: any) => api.post('/Auth/revoke-token', data),
  getMe: () => api.get('/Auth/me'),
  getHealth: () => api.get('/Auth/health'),
};

export const patientApi = {
  getAll: (search?: string, page = 1) => 
    api.get(`/Patients?search=${search || ''}&page=${page}`),
  getById: (id: string) => api.get(`/Patients/${id}`),
  create: (data: any) => api.post('/Patients', data),
  update: (id: string, data: any) => api.put(`/Patients/${id}`, data),
  delete: (id: string) => api.delete(`/Patients/${id}`),
  getRecords: (id: string) => api.get(`/Patients/${id}/medical-records`),
  getAppointments: (id: string) => api.get(`/Patients/${id}/appointments`),
  getMe: () => api.get('/Patients/me'),
};

export const appointmentApi = {
  getAll: (params?: any) => api.get('/Appointments', { params }),
  getById: (id: string) => api.get(`/Appointments/${id}`),
  create: (data: any) => api.post('/Appointments', data),
  updateStatus: (id: string, status: string) => api.put(`/Appointments/${id}/status`, `"${status}"`, {
    headers: { 'Content-Type': 'application/json' }
  }),
  delete: (id: string) => api.delete(`/Appointments/${id}`),
  getCalendarUrl: (id: string) => `${getRuntimeApiBaseUrl()}/Appointments/${id}/calendar`,
};

export const billingApi = {
  getInvoices: (params?: any) => api.get('/billing/invoices', { params }),
  getInvoiceById: (id: string) => api.get(`/billing/invoices/${id}`),
  payInvoice: (id: string) => api.post(`/billing/invoices/${id}/pay`),
  markInvoicePaid: (id: string) => api.post(`/billing/invoices/${id}/mark-paid`),
};

export const chatApi = {
  getDirectory: (params?: any) => api.get('/chat/directory', { params }),
  getMessages: (otherUserId: string, params?: any) => api.get(`/chat/messages/${otherUserId}`, { params }),
  getConversations: () => api.get('/chat/conversations'),
};

export const medicalRecordApi = {
  getAll: (params?: any) => api.get('/MedicalRecords', { params }),
  getById: (id: string) => api.get(`/MedicalRecords/${id}`),
  create: (data: any) => api.post('/MedicalRecords', data),
  update: (id: string, data: any) => api.put(`/MedicalRecords/${id}`, data),
  delete: (id: string) => api.delete(`/MedicalRecords/${id}`),
};

export const nurseApi = {
  getAll: (params?: any) => api.get('/Nurses', { params }),
  getById: (id: string) => api.get(`/Nurses/${id}`),
};

export const prescriptionApi = {
  getAll: (params?: any) => api.get('/Prescriptions', { params }),
  getById: (id: string) => api.get(`/Prescriptions/${id}`),
  create: (data: any) => api.post('/Prescriptions', data),
  requestRefill: (id: string) => api.post('/Prescriptions/refill', JSON.stringify(id), {
    headers: { 'Content-Type': 'application/json' }
  }),
  getRefills: (params?: any) => api.get('/Prescriptions/refills', { params }),
  processRefill: (id: string, status: 'Approved' | 'Denied') => api.patch(`/Prescriptions/refills/${id}`, { status }),
};

export const adminApi = {
  getUsers: (params?: any) => api.get('/admin/users', { params }),
  getStats: () => api.get('/admin/stats'),
};

// Hospital ERP v1 Modular Monolith API (Multi-Branch, Granular RBAC, Global MPI, Audit)
export const erpV1Api = {
  // Identity & Multi-Branch
  getBranches: () => api.get('/v1/branches'),
  createBranch: (data: any) => api.post('/v1/branches', data),
  getDepartments: (branchId: string) => api.get(`/v1/branches/${branchId}/departments`),
  createDepartment: (branchId: string, data: any) => api.post(`/v1/branches/${branchId}/departments`, data),
  getRoles: () => api.get('/v1/rbac/roles'),
  getMyPermissions: () => api.get('/v1/rbac/my-permissions'),
  assignBranchRole: (data: any) => api.post('/v1/rbac/assignments', data),
  getStaff: (params?: any) => api.get('/v1/staff', { params }),
  createStaffProfile: (data: any) => api.post('/v1/staff', data),

  // Enterprise Patients MPI (Global MRN)
  searchPatientsMpi: (params?: any) => api.get('/v1/patients', { params }),
  getPatientMpiById: (id: string) => api.get(`/v1/patients/${id}`),
  getPatientMpiByMrn: (mrn: string) => api.get(`/v1/patients/by-mrn/${encodeURIComponent(mrn)}`),
  registerPatientMpi: (data: any) => api.post('/v1/patients', data),
  updatePatientMpi: (id: string, data: any) => api.put(`/v1/patients/${id}`, data),
  softDeletePatientMpi: (id: string) => api.delete(`/v1/patients/${id}`),
  mergePatientMpi: (sourceId: string, targetPatientId: string) =>
    api.post(`/v1/patients/${sourceId}/merge`, { targetPatientId }),
  getPatientAllergies: (patientId: string) => api.get(`/v1/patients/${patientId}/allergies`),
  addPatientAllergy: (patientId: string, data: any) => api.post(`/v1/patients/${patientId}/allergies`, data),
  removePatientAllergy: (patientId: string, allergyId: string) =>
    api.delete(`/v1/patients/${patientId}/allergies/${allergyId}`),
  getPatientConsents: (patientId: string) => api.get(`/v1/patients/${patientId}/consents`),
  recordPatientConsent: (patientId: string, data: any) => api.post(`/v1/patients/${patientId}/consents`, data),

  // Audit & Break-Glass
  getAuditLogs: (params?: any) => api.get('/v1/audit/logs', { params }),
  getPhiAccessLogs: (params?: any) => api.get('/v1/audit/phi-access', { params }),
  invokeBreakGlass: (data: { patientId: string; resourceType: string; resourceId?: string; reason: string }) =>
    api.post('/v1/audit/break-glass', data),

  // Phase 2 — Billing & Revenue Cycle
  getChargeMaster: (category?: string) => api.get('/v1/billing/charge-master', { params: { category } }),
  upsertChargeMasterItem: (data: Record<string, unknown>) => api.post('/v1/billing/charge-master', data),
  getErpInvoices: (params?: Record<string, unknown>) => api.get('/v1/billing/invoices', { params }),
  getErpInvoiceById: (id: string) => api.get(`/v1/billing/invoices/${id}`),
  createErpInvoice: (data: Record<string, unknown>) => api.post('/v1/billing/invoices', data),
  applyInvoiceDiscount: (id: string, data: { amount: number }) =>
    api.post(`/v1/billing/invoices/${id}/discount`, data),
  collectInvoicePayment: (id: string, data: Record<string, unknown>, idempotencyKey: string) =>
    api.post(`/v1/billing/invoices/${id}/payments`, data, { headers: { 'Idempotency-Key': idempotencyKey } }),
  createInvoiceStripeIntent: (id: string) =>
    api.post(`/v1/billing/invoices/${id}/stripe-intent`),
  refundInvoicePayment: (id: string, data: Record<string, unknown>, idempotencyKey: string) =>
    api.post(`/v1/billing/invoices/${id}/refunds`, data, { headers: { 'Idempotency-Key': idempotencyKey } }),
  downloadInvoicePdf: (id: string) => api.get(`/v1/billing/invoices/${id}/pdf`, { responseType: 'blob' }),
  openCashierShift: (data: { openingFloat: number; branchId?: string }) => api.post('/v1/billing/shifts/open', data),
  closeCashierShift: (id: string, data: { countedCash: number }) => api.post(`/v1/billing/shifts/${id}/close`, data),

  // Phase 2 — Outpatient (OPD) & Queue
  getDoctorSchedule: (staffId: string) => api.get(`/v1/opd/doctors/${staffId}/schedule`),
  upsertDoctorSchedule: (staffId: string, data: Record<string, unknown>) =>
    api.put(`/v1/opd/doctors/${staffId}/schedule`, data),
  addDoctorLeave: (staffId: string, data: Record<string, unknown>) =>
    api.post(`/v1/opd/doctors/${staffId}/leaves`, data),
  getDoctorAvailableSlots: (staffId: string, date: string) =>
    api.get(`/v1/opd/doctors/${staffId}/slots`, { params: { date } }),
  getOpdAppointments: (params?: Record<string, unknown>) => api.get('/v1/opd/appointments', { params }),
  bookOpdAppointment: (data: Record<string, unknown>) => api.post('/v1/opd/appointments', data),
  transitionOpdAppointmentStatus: (id: string, status: string) =>
    api.patch(`/v1/opd/appointments/${id}/status`, { status }),
  checkInOpdQueue: (data: Record<string, unknown>) => api.post('/v1/opd/queue/check-in', data),
  getOpdQueueBoard: (params?: { departmentId?: string; date?: string }) => api.get('/v1/opd/queue/board', { params }),
  callOpdQueueToken: (tokenId: string, roomLabel?: string) =>
    api.patch(`/v1/opd/queue/${tokenId}/call`, { roomLabel }),
  updateOpdQueueTokenStatus: (tokenId: string, status: string) =>
    api.patch(`/v1/opd/queue/${tokenId}/status`, { status }),

  // Phase 2 — Clinical EMR
  getEncounters: (params?: Record<string, unknown>) => api.get('/v1/clinical/encounters', { params }),
  openEncounter: (data: Record<string, unknown>) => api.post('/v1/clinical/encounters', data),
  getEncounterById: (id: string) => api.get(`/v1/clinical/encounters/${id}`),
  recordVitals: (encounterId: string, data: Record<string, unknown>) =>
    api.post(`/v1/clinical/encounters/${encounterId}/vitals`, data),
  createClinicalNote: (encounterId: string, data: Record<string, unknown>) =>
    api.post(`/v1/clinical/encounters/${encounterId}/notes`, data),
  updateClinicalNote: (noteId: string, data: Record<string, unknown>) =>
    api.put(`/v1/clinical/notes/${noteId}`, data),
  signClinicalNote: (noteId: string, staffId?: string) =>
    api.post(`/v1/clinical/notes/${noteId}/sign`, { staffId }),
  addNoteAddendum: (noteId: string, addendumText: string) =>
    api.post(`/v1/clinical/notes/${noteId}/addenda`, { addendumText }),
  searchIcd10: (q?: string) => api.get('/v1/clinical/icd10', { params: { q } }),
  addEncounterDiagnosis: (encounterId: string, data: Record<string, unknown>) =>
    api.post(`/v1/clinical/encounters/${encounterId}/diagnoses`, data),
  getClinicalPrescriptions: (params?: Record<string, unknown>) => api.get('/v1/clinical/prescriptions', { params }),
  issueClinicalPrescription: (data: Record<string, unknown>) => api.post('/v1/clinical/prescriptions', data),
  downloadPrescriptionPdf: (id: string) => api.get(`/v1/clinical/prescriptions/${id}/pdf`, { responseType: 'blob' }),

  // Phase 2 — Pharmacy FEFO Inventory
  getPharmacyFormulary: (q?: string) => api.get('/v1/pharmacy/formulary', { params: { q } }),
  upsertPharmacyFormulary: (data: Record<string, unknown>) => api.post('/v1/pharmacy/formulary', data),
  getDrugBatches: (formularyItemId?: string) => api.get('/v1/pharmacy/batches', { params: { formularyItemId } }),
  receiveDrugBatch: (data: Record<string, unknown>) => api.post('/v1/pharmacy/batches', data),
  getPharmacyAlerts: (expiryDays = 30) => api.get('/v1/pharmacy/alerts', { params: { expiryDays } }),
  dispenseMedications: (data: Record<string, unknown>, idempotencyKey: string) =>
    api.post('/v1/pharmacy/dispense', data, { headers: { 'Idempotency-Key': idempotencyKey } }),
  getStockMovements: (params?: Record<string, unknown>) => api.get('/v1/pharmacy/stock-movements', { params }),
  getPharmacyRefills: (status?: string) => api.get('/v1/pharmacy/refills', { params: { status } }),
  createPharmacyRefill: (data: Record<string, unknown>) => api.post('/v1/pharmacy/refills', data),
  decidePharmacyRefill: (id: string, approve: boolean, decisionNotes?: string) =>
    api.patch(`/v1/pharmacy/refills/${id}/decision`, { approve, decisionNotes }),

  // Phase 2 — Laboratory LIS
  getLabCatalog: (department?: string) => api.get('/v1/lab/catalog', { params: { department } }),
  upsertLabCatalogItem: (data: Record<string, unknown>) => api.post('/v1/lab/catalog', data),
  getLabOrders: (params?: Record<string, unknown>) => api.get('/v1/lab/orders', { params }),
  createLabOrder: (data: Record<string, unknown>) => api.post('/v1/lab/orders', data),
  getLabOrderById: (id: string) => api.get(`/v1/lab/orders/${id}`),
  collectLabSample: (orderId: string, sampleType: string) =>
    api.post(`/v1/lab/orders/${orderId}/samples`, { sampleType }),
  receiveLabSample: (sampleId: string, accepted: boolean, rejectionReason?: string) =>
    api.patch(`/v1/lab/samples/${sampleId}/receive`, { accepted, rejectionReason }),
  enterLabResult: (itemId: string, data: Record<string, unknown>) =>
    api.put(`/v1/lab/order-items/${itemId}/result`, data),
  verifyLabResult: (itemId: string) => api.post(`/v1/lab/order-items/${itemId}/verify`),
  amendLabResult: (itemId: string, data: Record<string, unknown>) =>
    api.post(`/v1/lab/order-items/${itemId}/amend`, data),
  downloadLabReportPdf: (orderId: string) =>
    api.get(`/v1/lab/orders/${orderId}/report.pdf`, { responseType: 'blob' }),

  // Phase 3 — IPD / ADT Bed Management
  getIpdWards: () => api.get('/v1/ipd/wards'),
  createIpdWard: (data: Record<string, unknown>) => api.post('/v1/ipd/wards', data),
  addIpdBed: (wardId: string, data: Record<string, unknown>) => api.post(`/v1/ipd/wards/${wardId}/beds`, data),
  updateIpdBedStatus: (bedId: string, status: string) => api.patch(`/v1/ipd/beds/${bedId}/status`, { status }),
  getIpdCensus: () => api.get('/v1/ipd/census'),
  getIpdAdmissions: (params?: Record<string, unknown>) => api.get('/v1/ipd/admissions', { params }),
  admitPatient: (data: Record<string, unknown>) => api.post('/v1/ipd/admissions', data),
  getIpdAdmissionById: (id: string) => api.get(`/v1/ipd/admissions/${id}`),
  transferIpdBed: (admissionId: string, targetBedId: string, reason?: string) =>
    api.post(`/v1/ipd/admissions/${admissionId}/transfer`, { targetBedId, reason }),
  recordIpdMar: (admissionId: string, data: Record<string, unknown>) =>
    api.post(`/v1/ipd/admissions/${admissionId}/mar`, data),
  addIpdNursingNote: (admissionId: string, data: Record<string, unknown>) =>
    api.post(`/v1/ipd/admissions/${admissionId}/nursing-notes`, data),
  dischargeIpdPatient: (admissionId: string, data: Record<string, unknown>) =>
    api.post(`/v1/ipd/admissions/${admissionId}/discharge`, data),
  downloadDischargeSummaryPdf: (admissionId: string) =>
    api.get(`/v1/ipd/admissions/${admissionId}/discharge-summary.pdf`, { responseType: 'blob' }),

  // Phase 3 — Emergency Department (ER)
  getErTrackingBoard: () => api.get('/v1/er/board'),
  registerErArrival: (data: Record<string, unknown>) => api.post('/v1/er/visits', data),
  getErVisitById: (id: string) => api.get(`/v1/er/visits/${id}`),
  identifyErPatient: (visitId: string, patientId: string) =>
    api.patch(`/v1/er/visits/${visitId}/identify`, { patientId }),
  recordErTriage: (visitId: string, data: Record<string, unknown>) =>
    api.post(`/v1/er/visits/${visitId}/triage`, data),
  executeErDisposition: (visitId: string, data: Record<string, unknown>) =>
    api.post(`/v1/er/visits/${visitId}/disposition`, data),

  // Phase 3 — Radiology RIS / PACS
  getRadiologyCatalog: (modality?: string) => api.get('/v1/radiology/catalog', { params: { modality } }),
  upsertRadiologyProcedure: (data: Record<string, unknown>) => api.post('/v1/radiology/catalog', data),
  getRadiologyOrders: (params?: Record<string, unknown>) => api.get('/v1/radiology/orders', { params }),
  createRadiologyOrder: (data: Record<string, unknown>) => api.post('/v1/radiology/orders', data),
  getRadiologyOrderById: (id: string) => api.get(`/v1/radiology/orders/${id}`),
  attachDicomStudy: (orderId: string, data: Record<string, unknown>) =>
    api.post(`/v1/radiology/orders/${orderId}/study`, data),
  saveRadiologyReportDraft: (orderId: string, data: Record<string, unknown>) =>
    api.put(`/v1/radiology/orders/${orderId}/report`, data),
  finalizeRadiologyReport: (orderId: string) => api.post(`/v1/radiology/orders/${orderId}/report/finalize`),
  addRadiologyReportAddendum: (orderId: string, data: Record<string, unknown>) =>
    api.post(`/v1/radiology/orders/${orderId}/report/addendum`, data),
  downloadRadiologyReportPdf: (orderId: string) =>
    api.get(`/v1/radiology/orders/${orderId}/report.pdf`, { responseType: 'blob' }),

  // Phase 3 — HL7 FHIR R4 Interoperability
  getFhirMetadata: () => api.get(`${getRuntimeApiOrigin()}/fhir/r4/metadata`),
  getFhirPatientEverything: (patientId: string) =>
    api.get(`${getRuntimeApiOrigin()}/fhir/r4/Patient/${patientId}/$everything`, { headers: { Accept: 'application/fhir+json' } }),

  // Phase 4 — Finance Double-Entry General Ledger
  getGlAccounts: (accountType?: string) => api.get('/v1/finance/accounts', { params: { accountType } }),
  upsertGlAccount: (data: Record<string, unknown>) => api.post('/v1/finance/accounts', data),
  getGlJournals: (params?: Record<string, unknown>) => api.get('/v1/finance/journals', { params }),
  postGlJournal: (data: Record<string, unknown>, idempotencyKey: string) =>
    api.post('/v1/finance/journals', data, { headers: { 'Idempotency-Key': idempotencyKey } }),
  closeFiscalPeriod: (year: number, month: number) => api.post('/v1/finance/periods/close', { year, month }),
  getTrialBalance: (asOfDate?: string) => api.get('/v1/finance/reports/trial-balance', { params: { asOfDate } }),
  getIncomeStatement: (fromDate?: string, toDate?: string) =>
    api.get('/v1/finance/reports/income-statement', { params: { fromDate, toDate } }),

  // Phase 4 — Insurance & TPA Claims
  getInsurancePayers: () => api.get('/v1/insurance/payers'),
  upsertInsurancePayer: (data: Record<string, unknown>) => api.post('/v1/insurance/payers', data),
  getPatientPolicies: (patientId: string) => api.get('/v1/insurance/policies', { params: { patientId } }),
  createPatientPolicy: (data: Record<string, unknown>) => api.post('/v1/insurance/policies', data),
  requestPreAuth: (data: Record<string, unknown>) => api.post('/v1/insurance/pre-auths', data),
  decidePreAuth: (id: string, data: Record<string, unknown>) => api.patch(`/v1/insurance/pre-auths/${id}/decision`, data),
  getInsuranceClaims: (params?: Record<string, unknown>) => api.get('/v1/insurance/claims', { params }),
  submitInsuranceClaim: (data: Record<string, unknown>) => api.post('/v1/insurance/claims', data),
  settleInsuranceClaim: (id: string, data: Record<string, unknown>) => api.post(`/v1/insurance/claims/${id}/settle`, data),

  // Phase 4 — Supply Chain Procurement (PR -> PO -> GRN)
  getVendors: () => api.get('/v1/procurement/vendors'),
  upsertVendor: (data: Record<string, unknown>) => api.post('/v1/procurement/vendors', data),
  getPurchaseRequisitions: (status?: string) => api.get('/v1/procurement/requisitions', { params: { status } }),
  createPurchaseRequisition: (data: Record<string, unknown>) => api.post('/v1/procurement/requisitions', data),
  decidePurchaseRequisition: (id: string, approve: boolean) =>
    api.patch(`/v1/procurement/requisitions/${id}/decision`, { approve }),
  getPurchaseOrders: (status?: string) => api.get('/v1/procurement/purchase-orders', { params: { status } }),
  issuePurchaseOrder: (data: Record<string, unknown>) => api.post('/v1/procurement/purchase-orders', data),
  postGoodsReceiptNote: (poId: string, data: Record<string, unknown>, idempotencyKey: string) =>
    api.post(`/v1/procurement/purchase-orders/${poId}/grn`, data, { headers: { 'Idempotency-Key': idempotencyKey } }),

  // Phase 4 — Biomedical Assets CMMS
  getBiomedicalAssets: (params?: Record<string, unknown>) => api.get('/v1/assets/registry', { params }),
  registerBiomedicalAsset: (data: Record<string, unknown>) => api.post('/v1/assets/registry', data),
  getAssetComplianceAlerts: (daysAhead = 14) => api.get('/v1/assets/compliance-alerts', { params: { daysAhead } }),
  getMaintenanceWorkOrders: (status?: string) => api.get('/v1/assets/work-orders', { params: { status } }),
  openMaintenanceWorkOrder: (data: Record<string, unknown>) => api.post('/v1/assets/work-orders', data),
  completeMaintenanceWorkOrder: (id: string, data: Record<string, unknown>) =>
    api.post(`/v1/assets/work-orders/${id}/complete`, data),

  // Phase 4 — HR, Shift Roster & Payroll
  getShiftTemplates: () => api.get('/v1/hr/shifts'),
  getStaffRoster: (fromDate: string, toDate: string) => api.get('/v1/hr/roster', { params: { fromDate, toDate } }),
  assignStaffShift: (data: Record<string, unknown>) => api.post('/v1/hr/roster', data),
  requestStaffLeave: (data: Record<string, unknown>) => api.post('/v1/hr/leaves', data),
  decideStaffLeave: (id: string, approve: boolean) => api.patch(`/v1/hr/leaves/${id}/decision`, { approve }),
  upsertCompensationProfile: (data: Record<string, unknown>) => api.post('/v1/hr/compensation', data),
  getPayrollRuns: () => api.get('/v1/hr/payroll'),
  generatePayrollRun: (year: number, month: number, branchId?: string) =>
    api.post('/v1/hr/payroll/generate', { year, month, branchId }),
  approvePayrollRun: (id: string) => api.post(`/v1/hr/payroll/${id}/approve`),
};

export default api;
