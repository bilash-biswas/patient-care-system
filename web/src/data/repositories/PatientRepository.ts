import api from '@/core/api';
import { IPatientRepository } from '@/domain/repositories';
import { Patient } from '@/domain/entities';

export class PatientRepository implements IPatientRepository {
  async getPatients(search?: string, page = 1, pageSize = 12) {
    const response = await api.get('/Patients', {
      params: { search: search?.trim() || undefined, page, pageSize }
    });
    const rawData = response.data?.data;
    const items: Patient[] = Array.isArray(rawData)
      ? rawData
      : Array.isArray(rawData?.items)
        ? rawData.items
        : [];
    const pagination = response.data?.pagination;
    const totalCount =
      typeof pagination?.totalCount === 'number'
        ? pagination.totalCount
        : typeof rawData?.totalCount === 'number'
          ? rawData.totalCount
          : items.length;
    const effectivePageSize =
      typeof pagination?.pageSize === 'number' && pagination.pageSize > 0
        ? pagination.pageSize
        : pageSize;
    const totalPages =
      typeof pagination?.totalPages === 'number' && pagination.totalPages >= 0
        ? pagination.totalPages
        : Math.max(1, Math.ceil(totalCount / effectivePageSize));

    return {
      data: items,
      totalCount,
      page: typeof pagination?.page === 'number' ? pagination.page : page,
      pageSize: effectivePageSize,
      totalPages,
    };
  }

  async getPatientById(id: string) {
    const response = await api.get(`/Patients/${id}`);
    return response.data.data;
  }

  async createPatient(patient: Partial<Patient>) {
    const response = await api.post('/Patients', patient);
    return response.data.data;
  }

  async updatePatient(id: string, patient: Partial<Patient>) {
    const response = await api.put(`/Patients/${id}`, patient);
    return response.data.data;
  }

  async deletePatient(id: string) {
    await api.delete(`/Patients/${id}`);
  }
}
