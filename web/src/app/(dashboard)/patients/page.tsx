'use client';

import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Link from 'next/link';
import {
  Users,
  UserCheck,
  Droplets,
  BookOpen,
  ExternalLink,
  RefreshCw,
  AlertTriangle,
} from 'lucide-react';
import { Patient } from '@/domain/entities';
import { patientApi } from '@/core/api';
import { PatientTable } from '@/presentation/components/PatientTable';
import { AddPatientModal } from '@/presentation/components/AddPatientModal';
import { KpiCard } from '@/presentation/components/erp/ErpPrimitives';
import { Button } from '@/presentation/components/Button';
import { useAppDispatch, useAppSelector } from '@/presentation/store/hooks';
import { fetchPatients } from '@/presentation/store/slices/patientSlice';

export default function PatientsPage() {
  const dispatch = useAppDispatch();
  const { patients, totalCount, totalPages, isLoading, error } = useAppSelector(
    (state) => state.patients
  );
  const { user } = useAppSelector((state) => state.auth);
  const [currentPage, setCurrentPage] = useState(1);
  const [pageSize, setPageSize] = useState(12);
  const [searchInput, setSearchInput] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [editingPatient, setEditingPatient] = useState<Patient | null>(null);
  const [deletingPatient, setDeletingPatient] = useState<Patient | null>(null);
  const [isDeleting, setIsDeleting] = useState(false);

  // Debounce search input and automatically reset to page 1
  useEffect(() => {
    const timer = setTimeout(() => {
      setDebouncedSearch(searchInput.trim());
      setCurrentPage(1);
    }, 250);
    return () => clearTimeout(timer);
  }, [searchInput]);

  const loadPatients = useCallback(() => {
    void dispatch(
      fetchPatients({
        search: debouncedSearch || undefined,
        page: currentPage,
        pageSize,
      })
    );
  }, [dispatch, debouncedSearch, currentPage, pageSize]);

  useEffect(() => {
    loadPatients();
  }, [loadPatients]);

  // Guard against out-of-range page (e.g., after deleting or changing page size)
  useEffect(() => {
    if (!isLoading && totalPages > 0 && currentPage > totalPages) {
      const t = setTimeout(() => setCurrentPage(totalPages), 0);
      return () => clearTimeout(t);
    }
  }, [isLoading, totalPages, currentPage]);

  const topBloodGroup = useMemo(() => {
    if (patients.length === 0) return '—';
    const counts = new Map<string, number>();
    for (const p of patients) {
      if (p.bloodGroup) {
        counts.set(p.bloodGroup, (counts.get(p.bloodGroup) ?? 0) + 1);
      }
    }
    let best = '—';
    let max = 0;
    counts.forEach((c, bg) => {
      if (c > max) {
        max = c;
        best = bg;
      }
    });
    return best;
  }, [patients]);

  const handleConfirmDelete = async () => {
    if (!deletingPatient) return;
    setIsDeleting(true);
    try {
      await patientApi.delete(deletingPatient.id);
      setDeletingPatient(null);
      loadPatients();
    } catch {
      setDeletingPatient(null);
    } finally {
      setIsDeleting(false);
    }
  };

  const canDelete = user?.role === 'Admin' || user?.role === 'SuperAdmin';

  return (
    <div className="space-y-6">
      {/* Header */}
      <div className="flex flex-col md:flex-row md:items-center md:justify-between gap-4">
        <div>
          <h1 className="text-3xl font-black tracking-tight text-secondary-900 dark:text-white">
            Patient Explorer
          </h1>
          <p className="text-sm text-secondary-500 dark:text-slate-400 mt-1">
            Browse, search, and manage detailed clinical profiles for all registered patients.
          </p>
        </div>

        <div className="flex items-center gap-2.5 flex-wrap">
          <Link
            href="/erp/patients"
            className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl border border-primary-200 dark:border-primary-800/70 bg-primary-50/70 dark:bg-primary-950/40 text-primary-700 dark:text-primary-300 text-xs font-extrabold hover:bg-primary-100 dark:hover:bg-primary-950/70 transition-colors"
          >
            Global Patient MPI
            <ExternalLink className="w-3.5 h-3.5" />
          </Link>
          <button
            type="button"
            onClick={loadPatients}
            disabled={isLoading}
            title="Refresh patient list"
            className="p-2.5 rounded-xl border border-secondary-200 dark:border-slate-800 bg-white dark:bg-slate-900 text-secondary-600 dark:text-slate-300 hover:border-primary-400 transition-colors cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-4 h-4 ${isLoading ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </div>

      {/* Live KPI Summary Cards */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard
          label="Total Patients"
          value={totalCount.toLocaleString()}
          sublabel="Directory registry"
          icon={Users}
          tone="teal"
        />
        <KpiCard
          label="Loaded on Page"
          value={patients.length}
          sublabel={`Up to ${pageSize} per page`}
          icon={UserCheck}
          tone="blue"
        />
        <KpiCard
          label="Top Blood Group"
          value={topBloodGroup}
          sublabel="Current page cohort"
          icon={Droplets}
          tone="red"
        />
        <KpiCard
          label="Active Page"
          value={`${currentPage} / ${Math.max(1, totalPages)}`}
          sublabel="Live server pagination"
          icon={BookOpen}
          tone="purple"
        />
      </div>

      {/* Patient Cards & Table Explorer */}
      <PatientTable
        patients={patients}
        totalCount={totalCount}
        pageSize={pageSize}
        totalPages={totalPages}
        isLoading={isLoading}
        error={error}
        searchValue={searchInput}
        currentPage={currentPage}
        onPageChange={setCurrentPage}
        onPageSizeChange={(nextSize) => {
          setPageSize(nextSize);
          setCurrentPage(1);
        }}
        onSearch={setSearchInput}
        onRetry={loadPatients}
        onAddClick={() => {
          setEditingPatient(null);
          setIsModalOpen(true);
        }}
        onEditClick={(patient) => {
          setEditingPatient(patient);
          setIsModalOpen(true);
        }}
        onDeleteClick={(patient) => setDeletingPatient(patient)}
        canDelete={canDelete}
      />

      {/* Create / Edit Patient Modal */}
      {isModalOpen && (
        <AddPatientModal
          key={editingPatient?.id ?? 'new-patient'}
          isOpen={isModalOpen}
          patientToEdit={editingPatient}
          onClose={() => {
            setIsModalOpen(false);
            setEditingPatient(null);
          }}
          onSuccess={loadPatients}
        />
      )}

      {/* Delete Confirmation Modal */}
      {deletingPatient && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <div
            className="fixed inset-0 bg-slate-950/60 backdrop-blur-sm"
            onClick={() => !isDeleting && setDeletingPatient(null)}
          />
          <div className="relative z-10 w-full max-w-md rounded-2xl border border-red-200 dark:border-red-900/60 bg-white dark:bg-slate-950 p-6 shadow-2xl space-y-4">
            <div className="flex items-start gap-3">
              <div className="p-2.5 rounded-xl bg-red-50 dark:bg-red-950/50 text-red-600 dark:text-red-400 shrink-0">
                <AlertTriangle className="w-5 h-5" />
              </div>
              <div>
                <h3 className="text-base font-black text-secondary-900 dark:text-white">
                  Delete Patient Record?
                </h3>
                <p className="text-xs text-secondary-500 dark:text-slate-400 mt-1">
                  This will remove{' '}
                  <strong className="text-secondary-900 dark:text-white">
                    {deletingPatient.firstName} {deletingPatient.lastName}
                  </strong>{' '}
                  from the active patient directory.
                </p>
              </div>
            </div>

            <div className="flex justify-end gap-2.5 pt-2">
              <Button
                variant="outline"
                size="sm"
                disabled={isDeleting}
                onClick={() => setDeletingPatient(null)}
                className="rounded-xl text-xs"
              >
                Cancel
              </Button>
              <Button
                variant="primary"
                size="sm"
                isLoading={isDeleting}
                onClick={handleConfirmDelete}
                className="rounded-xl text-xs !bg-red-600 hover:!bg-red-700 !from-red-600 !to-red-700"
              >
                Delete Patient
              </Button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
