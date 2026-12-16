import React from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { PatientTable } from '@/presentation/components/PatientTable';
import { patientApi } from '@/core/api';
import type { Patient } from '@/domain/entities';

const pushMock = vi.fn();
vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: pushMock }),
}));

const samplePatients: Patient[] = [
  {
    id: '6851b63f-1ace-40ca-8e2b-1d950dcd0bb3',
    firstName: 'Elena',
    lastName: 'Vance',
    gender: 'Female',
    dateOfBirth: '1991-05-14T00:00:00Z',
    age: 35,
    bloodGroup: 'A+',
    address: '420 Oak Ave, Metro City',
    phone: '+1-555-0101',
    insuranceProvider: 'BlueCross',
    insurancePolicyNumber: 'BC-2026-99401',
    createdAt: '2026-07-03T12:00:00Z',
  },
  {
    id: '5ae2caba-3395-4f38-bf8c-c6a04268899f',
    firstName: 'Marcus',
    lastName: 'Wright',
    gender: 'Male',
    dateOfBirth: '1979-02-11T00:00:00Z',
    age: 47,
    bloodGroup: 'O+',
    address: '120 Maple Ave, Metro City',
    phone: '+1-555-0141',
    createdAt: '2026-07-04T12:00:00Z',
  },
];

describe('PatientTable (Patient Explorer Cards & Pagination)', () => {
  it('renders redesigned Patient Cards by default, switches to Table view, and computes exact totalPages from pageSize', async () => {
    const user = userEvent.setup();
    const onPageChange = vi.fn();
    const onEditClick = vi.fn();
    const onDeleteClick = vi.fn();

    render(
      <PatientTable
        patients={samplePatients}
        totalCount={1002}
        pageSize={20}
        totalPages={51}
        isLoading={false}
        currentPage={1}
        onSearch={vi.fn()}
        onPageChange={onPageChange}
        onEditClick={onEditClick}
        onDeleteClick={onDeleteClick}
      />
    );

    // Card grid renders by default
    expect(screen.getByTestId('patient-card-grid')).toBeInTheDocument();
    expect(screen.getAllByTestId('patient-card')).toHaveLength(2);
    expect(screen.getByText('Elena Vance')).toBeInTheDocument();
    expect(screen.getByText('Marcus Wright')).toBeInTheDocument();

    // Exact pagination: max page is 51 (NOT 101!)
    expect(screen.getByRole('button', { name: '51' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '101' })).not.toBeInTheDocument();

    // Clicking page 51 delegates cleanly
    await user.click(screen.getByRole('button', { name: '51' }));
    expect(onPageChange).toHaveBeenCalledWith(51);

    // Edit & Delete callbacks work
    await user.click(screen.getByRole('button', { name: 'Edit Elena Vance' }));
    expect(onEditClick).toHaveBeenCalledWith(samplePatients[0]);

    await user.click(screen.getByRole('button', { name: 'Delete Elena Vance' }));
    expect(onDeleteClick).toHaveBeenCalledWith(samplePatients[0]);

    // Switch to Table view
    await user.click(screen.getByRole('button', { name: /Table/i }));
    expect(screen.queryByTestId('patient-card-grid')).not.toBeInTheDocument();
    expect(screen.getByRole('table')).toBeInTheDocument();
  });

  it('loads live appointments and medical records inside the View Chart modal and routes to Medical History', async () => {
    const user = userEvent.setup();
    vi.spyOn(patientApi, 'getAppointments').mockResolvedValueOnce({
      data: { success: true, data: [{ id: 'a1' }, { id: 'a2' }] },
    } as never);
    vi.spyOn(patientApi, 'getRecords').mockResolvedValueOnce({
      data: {
        success: true,
        data: [
          {
            id: 'r1',
            diagnosis: 'Essential Hypertension',
            treatment: 'Amlodipine 5mg OD',
            visitDate: '2026-07-05T00:00:00Z',
          },
        ],
      },
    } as never);

    render(
      <PatientTable
        patients={samplePatients}
        totalCount={2}
        pageSize={12}
        totalPages={1}
        isLoading={false}
        currentPage={1}
        onSearch={vi.fn()}
        onPageChange={vi.fn()}
      />
    );

    const viewButtons = screen.getAllByRole('button', { name: /View Chart/i });
    await user.click(viewButtons[0]);

    await waitFor(() => {
      expect(screen.getByText('Essential Hypertension')).toBeInTheDocument();
    });

    await user.click(screen.getByRole('button', { name: /Access Medical History/i }));
    expect(pushMock).toHaveBeenCalledWith('/medical-records');
  });
});
