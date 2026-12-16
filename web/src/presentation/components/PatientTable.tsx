'use client';

import React, { useEffect, useMemo, useState } from 'react';
import { useRouter } from 'next/navigation';
import { Appointment, MedicalRecord, Patient } from '@/domain/entities';
import { patientApi } from '@/core/api';
import {
  Search,
  UserPlus,
  ChevronLeft,
  ChevronRight,
  Filter,
  Eye,
  Edit2,
  Trash2,
  Calendar,
  Droplets,
  User,
  ArrowUpDown,
  X,
  Phone,
  MapPin,
  ShieldCheck,
  LayoutGrid,
  List,
  ClipboardList,
  HeartPulse,
  RefreshCw,
  AlertCircle,
} from 'lucide-react';
import { Button, cn } from './Button';
import { Card } from './Card';

export interface PatientTableProps {
  patients: Patient[];
  totalCount: number;
  pageSize?: number;
  totalPages?: number;
  isLoading: boolean;
  error?: string | null;
  searchValue?: string;
  onSearch: (term: string) => void;
  onPageChange: (page: number) => void;
  onPageSizeChange?: (size: number) => void;
  onRetry?: () => void;
  currentPage: number;
  onAddClick?: () => void;
  onEditClick?: (patient: Patient) => void;
  onDeleteClick?: (patient: Patient) => void;
  canDelete?: boolean;
}

function calculateAge(patient: Patient): number {
  if (typeof patient.age === 'number' && !Number.isNaN(patient.age)) {
    return patient.age;
  }
  if (!patient.dateOfBirth) return 0;
  const dob = new Date(patient.dateOfBirth);
  if (Number.isNaN(dob.getTime())) return 0;
  const today = new Date();
  let age = today.getFullYear() - dob.getFullYear();
  const monthDiff = today.getMonth() - dob.getMonth();
  if (monthDiff < 0 || (monthDiff === 0 && today.getDate() < dob.getDate())) {
    age--;
  }
  return Math.max(0, age);
}

function formatDateSafe(value?: string): string {
  if (!value) return '—';
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric' });
}

function getInitials(patient: Patient): string {
  const f = (patient.firstName || 'P').trim()[0] || 'P';
  const l = (patient.lastName || '').trim()[0] || '';
  return `${f}${l}`.toUpperCase();
}

function getGenderAccent(gender?: string): {
  bar: string;
  avatar: string;
  badge: string;
} {
  const g = (gender || '').toLowerCase();
  if (g === 'female') {
    return {
      bar: 'from-rose-500 via-pink-500 to-fuchsia-500',
      avatar:
        'bg-rose-50 dark:bg-rose-950/50 text-rose-700 dark:text-rose-300 border-rose-200/70 dark:border-rose-800/60',
      badge:
        'bg-rose-50 dark:bg-rose-950/40 text-rose-700 dark:text-rose-300 border-rose-200/60 dark:border-rose-800/50',
    };
  }
  if (g === 'male') {
    return {
      bar: 'from-primary-500 via-teal-500 to-cyan-500',
      avatar:
        'bg-primary-50 dark:bg-primary-950/50 text-primary-700 dark:text-primary-300 border-primary-200/70 dark:border-primary-800/60',
      badge:
        'bg-blue-50 dark:bg-blue-950/40 text-blue-700 dark:text-blue-300 border-blue-200/60 dark:border-blue-800/50',
    };
  }
  return {
    bar: 'from-violet-500 via-purple-500 to-indigo-500',
    avatar:
      'bg-violet-50 dark:bg-violet-950/50 text-violet-700 dark:text-violet-300 border-violet-200/70 dark:border-violet-800/60',
    badge:
      'bg-violet-50 dark:bg-violet-950/40 text-violet-700 dark:text-violet-300 border-violet-200/60 dark:border-violet-800/50',
  };
}

export const PatientTable = ({
  patients,
  totalCount,
  pageSize = 12,
  totalPages: propTotalPages,
  isLoading,
  error,
  searchValue,
  onSearch,
  onPageChange,
  onPageSizeChange,
  onRetry,
  currentPage,
  onAddClick,
  onEditClick,
  onDeleteClick,
  canDelete = true,
}: PatientTableProps) => {
  const router = useRouter();
  const safePageSize = Math.max(1, pageSize);
  const computedTotalPages =
    typeof propTotalPages === 'number' && propTotalPages > 0
      ? propTotalPages
      : Math.max(1, Math.ceil(totalCount / safePageSize));

  const [viewMode, setViewMode] = useState<'cards' | 'table'>('cards');
  const [selectedPatient, setSelectedPatient] = useState<Patient | null>(null);
  const [isViewModalOpen, setIsViewModalOpen] = useState(false);
  const [isFilterOpen, setIsFilterOpen] = useState(false);
  const [genderFilter, setGenderFilter] = useState('All');
  const [bloodFilter, setBloodFilter] = useState('All');
  const [sortAsc, setSortAsc] = useState(true);
  const [localSearch, setLocalSearch] = useState(searchValue ?? '');
  const displaySearch = searchValue !== undefined ? searchValue : localSearch;

  // Live clinical preview inside Patient Detail Modal
  const [patientHistory, setPatientHistory] = useState<{
    loading: boolean;
    appointments: Appointment[];
    records: MedicalRecord[];
  }>({ loading: false, appointments: [], records: [] });

  useEffect(() => {
    if (!isViewModalOpen || !selectedPatient) return;
    let cancelled = false;

    Promise.allSettled([
      patientApi.getAppointments(selectedPatient.id),
      patientApi.getRecords(selectedPatient.id),
    ]).then(([apptRes, recRes]) => {
      if (cancelled) return;
      const appointments =
        apptRes.status === 'fulfilled' && Array.isArray(apptRes.value.data?.data)
          ? (apptRes.value.data.data as Appointment[])
          : [];
      const records =
        recRes.status === 'fulfilled' && Array.isArray(recRes.value.data?.data)
          ? (recRes.value.data.data as MedicalRecord[])
          : [];
      setPatientHistory({ loading: false, appointments, records });
    });

    return () => {
      cancelled = true;
    };
  }, [isViewModalOpen, selectedPatient]);

  const filteredPatients = useMemo(() => {
    const filtered = patients.filter((p) => {
      const matchesGender =
        genderFilter === 'All' || (p.gender || '').toLowerCase() === genderFilter.toLowerCase();
      const matchesBlood = bloodFilter === 'All' || p.bloodGroup === bloodFilter;
      return matchesGender && matchesBlood;
    });

    return [...filtered].sort((a, b) => {
      const nameA = `${a.firstName || ''} ${a.lastName || ''}`.trim();
      const nameB = `${b.firstName || ''} ${b.lastName || ''}`.trim();
      const cmp = nameA.localeCompare(nameB, undefined, { numeric: true, sensitivity: 'base' });
      return sortAsc ? cmp : -cmp;
    });
  }, [patients, genderFilter, bloodFilter, sortAsc]);

  const getPageNumbers = () => {
    const pages: (number | '...')[] = [];
    const maxVisible = 5;
    if (computedTotalPages <= maxVisible) {
      for (let i = 1; i <= computedTotalPages; i++) pages.push(i);
    } else {
      pages.push(1);
      if (currentPage > 3) pages.push('...');
      const start = Math.max(2, currentPage - 1);
      const end = Math.min(computedTotalPages - 1, currentPage + 1);
      for (let i = start; i <= end; i++) pages.push(i);
      if (currentPage < computedTotalPages - 2) pages.push('...');
      pages.push(computedTotalPages);
    }
    return pages;
  };

  const rangeStart = totalCount === 0 || patients.length === 0 ? 0 : (currentPage - 1) * safePageSize + 1;
  const rangeEnd = totalCount === 0 || patients.length === 0 ? 0 : Math.min(totalCount, rangeStart + patients.length - 1);
  const activeFilterCount = (genderFilter !== 'All' ? 1 : 0) + (bloodFilter !== 'All' ? 1 : 0);

  const openViewModal = (patient: Patient) => {
    setPatientHistory({ loading: true, appointments: [], records: [] });
    setSelectedPatient(patient);
    setIsViewModalOpen(true);
  };

  return (
    <div className="space-y-5">
      {/* Toolbar: Search, View Toggle, Filters & Add */}
      <div className="flex flex-col lg:flex-row lg:items-center justify-between gap-3">
        <div className="relative flex-1 max-w-lg group">
          <Search className="absolute left-3.5 top-1/2 -translate-y-1/2 w-4 h-4 text-secondary-400 group-focus-within:text-primary-500 transition-colors" />
          <input
            type="text"
            value={displaySearch}
            placeholder="Search patients by name, phone, or address..."
            aria-label="Search patients"
            className="input-field w-full !pl-10 !pr-9 py-2.5 text-xs bg-white dark:bg-slate-900 shadow-sm"
            onChange={(e) => {
              setLocalSearch(e.target.value);
              onSearch(e.target.value);
            }}
          />
          {displaySearch && (
            <button
              type="button"
              aria-label="Clear patient search"
              onClick={() => {
                setLocalSearch('');
                onSearch('');
              }}
              className="absolute right-3 top-1/2 -translate-y-1/2 p-0.5 rounded-md text-secondary-400 hover:text-secondary-700 dark:hover:text-slate-200 cursor-pointer"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2.5">
          {/* Card / Table View Switcher */}
          <div
            role="group"
            aria-label="Patient layout mode"
            className="inline-flex items-center p-1 rounded-xl bg-secondary-100/80 dark:bg-slate-900 border border-secondary-200/70 dark:border-slate-800"
          >
            <button
              type="button"
              onClick={() => setViewMode('cards')}
              aria-pressed={viewMode === 'cards'}
              className={cn(
                'inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold transition-all cursor-pointer',
                viewMode === 'cards'
                  ? 'bg-white dark:bg-slate-800 text-primary-600 dark:text-primary-400 shadow-sm'
                  : 'text-secondary-500 dark:text-slate-400 hover:text-secondary-900 dark:hover:text-white'
              )}
            >
              <LayoutGrid className="w-3.5 h-3.5" />
              Cards
            </button>
            <button
              type="button"
              onClick={() => setViewMode('table')}
              aria-pressed={viewMode === 'table'}
              className={cn(
                'inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold transition-all cursor-pointer',
                viewMode === 'table'
                  ? 'bg-white dark:bg-slate-800 text-primary-600 dark:text-primary-400 shadow-sm'
                  : 'text-secondary-500 dark:text-slate-400 hover:text-secondary-900 dark:hover:text-white'
              )}
            >
              <List className="w-3.5 h-3.5" />
              Table
            </button>
          </div>

          <Button
            variant="outline"
            size="sm"
            onClick={() => setIsFilterOpen(!isFilterOpen)}
            className={cn(
              'flex items-center transition-all rounded-xl',
              (isFilterOpen || activeFilterCount > 0) &&
                'bg-primary-50 dark:bg-primary-950/30 border-primary-500 text-primary-600 dark:text-primary-400'
            )}
          >
            <Filter className="w-3.5 h-3.5 mr-1.5" />
            Filters
            {activeFilterCount > 0 && (
              <span className="ml-1.5 px-1.5 py-0.5 rounded-full text-[10px] font-black bg-primary-600 text-white">
                {activeFilterCount}
              </span>
            )}
          </Button>

          {onAddClick && (
            <Button
              variant="primary"
              size="sm"
              onClick={onAddClick}
              className="flex items-center rounded-xl shadow-md"
            >
              <UserPlus className="w-4 h-4 mr-1.5" />
              Add Patient
            </Button>
          )}
        </div>
      </div>

      {/* Expandable Filter Panel */}
      {isFilterOpen && (
        <Card className="p-5 border border-secondary-200/70 dark:border-slate-800 bg-white dark:bg-slate-900/70 shadow-sm rounded-2xl grid grid-cols-1 md:grid-cols-4 gap-4 items-end">
          <div>
            <label className="block text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest mb-1.5">
              Gender
            </label>
            <select
              value={genderFilter}
              onChange={(e) => setGenderFilter(e.target.value)}
              className="w-full bg-white dark:bg-slate-950 border border-secondary-200 dark:border-slate-800 rounded-xl px-3 py-2 text-xs font-semibold outline-none focus:border-primary-500 text-secondary-900 dark:text-white"
            >
              <option value="All">All Genders</option>
              <option value="Male">Male</option>
              <option value="Female">Female</option>
              <option value="Other">Other</option>
            </select>
          </div>

          <div>
            <label className="block text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest mb-1.5">
              Blood Group
            </label>
            <select
              value={bloodFilter}
              onChange={(e) => setBloodFilter(e.target.value)}
              className="w-full bg-white dark:bg-slate-950 border border-secondary-200 dark:border-slate-800 rounded-xl px-3 py-2 text-xs font-semibold outline-none focus:border-primary-500 text-secondary-900 dark:text-white"
            >
              <option value="All">All Blood Groups</option>
              {['A+', 'A-', 'B+', 'B-', 'AB+', 'AB-', 'O+', 'O-'].map((bg) => (
                <option key={bg} value={bg}>
                  {bg}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label className="block text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest mb-1.5">
              Sort Order
            </label>
            <button
              type="button"
              onClick={() => setSortAsc((prev) => !prev)}
              className="w-full flex items-center justify-between bg-white dark:bg-slate-950 border border-secondary-200 dark:border-slate-800 rounded-xl px-3 py-2 text-xs font-semibold text-secondary-900 dark:text-white hover:border-primary-500 cursor-pointer"
            >
              <span>{sortAsc ? 'Name (A → Z)' : 'Name (Z → A)'}</span>
              <ArrowUpDown className="w-3.5 h-3.5 text-secondary-400" />
            </button>
          </div>

          <div className="flex justify-end">
            <Button
              variant="outline"
              size="sm"
              onClick={() => {
                setGenderFilter('All');
                setBloodFilter('All');
                setSortAsc(true);
              }}
              className="text-xs font-bold rounded-xl py-2"
            >
              Reset Filters
            </Button>
          </div>
        </Card>
      )}

      {/* Error State Banner */}
      {error && (
        <div className="p-4 rounded-2xl bg-red-50 dark:bg-red-950/40 border border-red-200 dark:border-red-900/60 flex items-center justify-between gap-4">
          <div className="flex items-center gap-3 text-red-700 dark:text-red-300">
            <AlertCircle className="w-5 h-5 shrink-0" />
            <div>
              <p className="text-xs font-extrabold">Unable to load patients</p>
              <p className="text-xs opacity-80">{error}</p>
            </div>
          </div>
          {onRetry && (
            <Button variant="outline" size="sm" onClick={onRetry} className="rounded-xl text-xs shrink-0">
              <RefreshCw className="w-3.5 h-3.5 mr-1.5" />
              Retry
            </Button>
          )}
        </div>
      )}

      {/* CARD GRID VIEW */}
      {viewMode === 'cards' ? (
        isLoading ? (
          <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 2xl:grid-cols-4 gap-5">
            {Array.from({ length: Math.min(safePageSize, 8) }).map((_, i) => (
              <div
                key={`card-skeleton-${i}`}
                className="rounded-2xl border border-secondary-200/70 dark:border-slate-800 bg-white dark:bg-slate-900/70 p-5 space-y-4"
              >
                <div className="flex items-center gap-3.5">
                  <div className="w-12 h-12 rounded-2xl animate-shimmer shrink-0" />
                  <div className="flex-1 space-y-2">
                    <div className="h-4 w-3/4 rounded animate-shimmer" />
                    <div className="h-3 w-1/2 rounded animate-shimmer" />
                  </div>
                </div>
                <div className="space-y-2">
                  <div className="h-3 w-full rounded animate-shimmer" />
                  <div className="h-3 w-4/5 rounded animate-shimmer" />
                </div>
                <div className="h-9 w-full rounded-xl animate-shimmer" />
              </div>
            ))}
          </div>
        ) : filteredPatients.length === 0 ? (
          <div className="glass-card rounded-2xl border border-secondary-200/70 dark:border-slate-800 py-16 px-6 text-center">
            <div className="w-14 h-14 mx-auto mb-3 rounded-2xl bg-secondary-100 dark:bg-slate-800 flex items-center justify-center">
              <User className="w-7 h-7 text-secondary-400 dark:text-slate-500" />
            </div>
            <p className="font-extrabold text-sm text-secondary-900 dark:text-white">No patients found</p>
            <p className="text-xs text-secondary-500 dark:text-slate-400 mt-1">
              {currentPage > 1
                ? 'This page has no matching patients. Try returning to Page 1 or clearing filters.'
                : 'Try adjusting your search query or register a new patient.'}
            </p>
            <div className="mt-4 flex items-center justify-center gap-2.5">
              {currentPage > 1 && (
                <Button variant="outline" size="sm" onClick={() => onPageChange(1)} className="rounded-xl text-xs">
                  Go to Page 1
                </Button>
              )}
              {activeFilterCount > 0 && (
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => {
                    setGenderFilter('All');
                    setBloodFilter('All');
                  }}
                  className="rounded-xl text-xs"
                >
                  Clear Filters
                </Button>
              )}
            </div>
          </div>
        ) : (
          <div
            data-testid="patient-card-grid"
            className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 2xl:grid-cols-4 gap-5"
          >
            {filteredPatients.map((patient) => {
              const accent = getGenderAccent(patient.gender);
              const age = calculateAge(patient);
              return (
                <article
                  key={patient.id}
                  data-testid="patient-card"
                  className="group relative rounded-2xl border border-secondary-200/75 dark:border-slate-800 bg-white dark:bg-slate-900/80 shadow-sm hover:shadow-lg hover:border-primary-300 dark:hover:border-primary-700/70 transition-all duration-200 overflow-hidden flex flex-col"
                >
                  {/* Top Accent Strip */}
                  <div className={`h-1.5 w-full bg-gradient-to-r ${accent.bar}`} />

                  <div className="p-5 flex-1 flex flex-col gap-4">
                    {/* Card Header */}
                    <div className="flex items-start justify-between gap-3">
                      <div className="flex items-center gap-3 min-w-0">
                        <div
                          className={`w-12 h-12 rounded-2xl border flex items-center justify-center font-black text-sm shrink-0 ${accent.avatar}`}
                        >
                          {getInitials(patient)}
                        </div>
                        <div className="min-w-0">
                          <h3 className="font-extrabold text-sm text-secondary-900 dark:text-white truncate">
                            {patient.firstName || 'Patient'} {patient.lastName || ''}
                          </h3>
                          <p className="text-[11px] font-bold text-secondary-400 dark:text-slate-500 uppercase tracking-wider mt-0.5">
                            ID #{patient.id?.slice(0, 8)}
                          </p>
                        </div>
                      </div>

                      {patient.bloodGroup && (
                        <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full text-[11px] font-black bg-red-50 dark:bg-red-950/50 text-red-600 dark:text-red-400 border border-red-200/70 dark:border-red-900/60 shrink-0">
                          <Droplets className="w-3 h-3 fill-current" />
                          {patient.bloodGroup}
                        </span>
                      )}
                    </div>

                    {/* Demographics Pill Row */}
                    <div className="flex items-center gap-2 flex-wrap">
                      <span
                        className={`inline-flex items-center px-2.5 py-0.5 rounded-lg text-[11px] font-bold border ${accent.badge}`}
                      >
                        {patient.gender || 'Unspecified'}
                      </span>
                      <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-lg text-[11px] font-bold bg-secondary-100/80 dark:bg-slate-800 text-secondary-700 dark:text-slate-300">
                        <HeartPulse className="w-3 h-3 text-primary-500" />
                        {age} yrs
                      </span>
                      <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-lg text-[11px] font-semibold bg-secondary-100/80 dark:bg-slate-800 text-secondary-600 dark:text-slate-400">
                        <ShieldCheck className="w-3 h-3 text-emerald-500" />
                        {patient.insuranceProvider || 'Self-Pay'}
                      </span>
                    </div>

                    {/* Contact & Registration Metadata */}
                    <div className="space-y-2 pt-2 border-t border-secondary-100 dark:border-slate-800/80 text-xs">
                      <div className="flex items-center gap-2 text-secondary-700 dark:text-slate-300">
                        <Phone className="w-3.5 h-3.5 text-secondary-400 dark:text-slate-500 shrink-0" />
                        <span className="truncate font-semibold">{patient.phone || 'No phone on file'}</span>
                      </div>
                      <div className="flex items-center gap-2 text-secondary-600 dark:text-slate-400">
                        <MapPin className="w-3.5 h-3.5 text-secondary-400 dark:text-slate-500 shrink-0" />
                        <span className="truncate" title={patient.address || ''}>
                          {patient.address || 'No address on file'}
                        </span>
                      </div>
                      <div className="flex items-center gap-2 text-secondary-500 dark:text-slate-500">
                        <Calendar className="w-3.5 h-3.5 text-primary-500 shrink-0" />
                        <span>Registered {formatDateSafe(patient.createdAt)}</span>
                      </div>
                    </div>
                  </div>

                  {/* Action Footer */}
                  <div className="px-4 py-3 bg-secondary-50/70 dark:bg-slate-950/60 border-t border-secondary-200/60 dark:border-slate-800 flex items-center justify-between gap-2">
                    <button
                      type="button"
                      onClick={() => openViewModal(patient)}
                      className="flex-1 inline-flex items-center justify-center gap-1.5 py-2 px-3 rounded-xl bg-primary-600 hover:bg-primary-700 text-white text-xs font-extrabold transition-colors cursor-pointer"
                    >
                      <Eye className="w-3.5 h-3.5" />
                      View Chart
                    </button>

                    {onEditClick && (
                      <button
                        type="button"
                        aria-label={`Edit ${patient.firstName} ${patient.lastName}`}
                        title="Edit patient"
                        onClick={() => onEditClick(patient)}
                        className="p-2 rounded-xl border border-secondary-200 dark:border-slate-800 bg-white dark:bg-slate-900 text-secondary-600 dark:text-slate-300 hover:text-blue-600 dark:hover:text-blue-400 hover:border-blue-300 dark:hover:border-blue-800 transition-colors cursor-pointer"
                      >
                        <Edit2 className="w-3.5 h-3.5" />
                      </button>
                    )}

                    {canDelete && onDeleteClick && (
                      <button
                        type="button"
                        aria-label={`Delete ${patient.firstName} ${patient.lastName}`}
                        title="Delete patient"
                        onClick={() => onDeleteClick(patient)}
                        className="p-2 rounded-xl border border-secondary-200 dark:border-slate-800 bg-white dark:bg-slate-900 text-secondary-600 dark:text-slate-300 hover:text-red-600 dark:hover:text-red-400 hover:border-red-300 dark:hover:border-red-800 transition-colors cursor-pointer"
                      >
                        <Trash2 className="w-3.5 h-3.5" />
                      </button>
                    )}
                  </div>
                </article>
              );
            })}
          </div>
        )
      ) : (
        /* CLEAN TABLE VIEW */
        <div className="glass-card rounded-2xl overflow-hidden shadow-sm border border-secondary-200/70 dark:border-slate-800">
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse text-xs">
              <thead>
                <tr className="border-b border-secondary-200/60 dark:border-slate-800 bg-secondary-50/70 dark:bg-slate-900/60">
                  <th className="px-6 py-4 font-bold text-secondary-500 dark:text-slate-400 uppercase tracking-widest text-[10px]">
                    <button
                      type="button"
                      onClick={() => setSortAsc((prev) => !prev)}
                      className="flex items-center space-x-1 cursor-pointer hover:text-secondary-900 dark:hover:text-white transition-colors"
                    >
                      <span>Patient Profile</span>
                      <ArrowUpDown className="w-3.5 h-3.5" />
                    </button>
                  </th>
                  <th className="px-6 py-4 font-bold text-secondary-500 dark:text-slate-400 uppercase tracking-widest text-[10px]">
                    Demographics
                  </th>
                  <th className="px-6 py-4 font-bold text-secondary-500 dark:text-slate-400 uppercase tracking-widest text-[10px]">
                    Contact & Insurance
                  </th>
                  <th className="px-6 py-4 font-bold text-secondary-500 dark:text-slate-400 uppercase tracking-widest text-[10px]">
                    Date Registered
                  </th>
                  <th className="px-6 py-4 font-bold text-secondary-500 dark:text-slate-400 uppercase tracking-widest text-[10px] text-right">
                    Actions
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-secondary-100 dark:divide-slate-800/70">
                {isLoading ? (
                  Array.from({ length: 5 }).map((_, i) => (
                    <tr key={`skeleton-${i}`}>
                      <td className="px-6 py-4"><div className="h-10 rounded animate-shimmer w-full" /></td>
                      <td className="px-6 py-4"><div className="h-4 rounded animate-shimmer w-1/2" /></td>
                      <td className="px-6 py-4"><div className="h-4 rounded animate-shimmer w-1/2" /></td>
                      <td className="px-6 py-4"><div className="h-4 rounded animate-shimmer w-1/3" /></td>
                      <td className="px-6 py-4"><div className="h-8 rounded animate-shimmer w-24 ml-auto" /></td>
                    </tr>
                  ))
                ) : filteredPatients.length === 0 ? (
                  <tr>
                    <td colSpan={5} className="px-6 py-16 text-center text-secondary-500 dark:text-slate-400">
                      <User className="w-10 h-10 mx-auto mb-3 text-secondary-300 dark:text-slate-700" />
                      <p className="font-bold text-sm text-secondary-900 dark:text-white">No patients found</p>
                      <p className="text-xs text-secondary-400 mt-1">Try modifying search terms or returning to page 1.</p>
                    </td>
                  </tr>
                ) : (
                  filteredPatients.map((patient) => {
                    const accent = getGenderAccent(patient.gender);
                    const age = calculateAge(patient);
                    return (
                      <tr
                        key={patient.id}
                        className="hover:bg-primary-50/30 dark:hover:bg-slate-800/40 transition-colors"
                      >
                        <td className="px-6 py-4">
                          <div className="flex items-center space-x-3.5">
                            <div
                              className={`w-10 h-10 rounded-xl border flex items-center justify-center font-extrabold text-xs ${accent.avatar}`}
                            >
                              {getInitials(patient)}
                            </div>
                            <div>
                              <p className="font-extrabold text-secondary-900 dark:text-white text-sm leading-snug">
                                {patient.firstName || 'Patient'} {patient.lastName || ''}
                              </p>
                              <p className="text-[10px] text-secondary-400 dark:text-slate-500 font-bold mt-0.5 uppercase tracking-widest">
                                ID: #{patient.id?.slice(0, 8) || ''}
                              </p>
                            </div>
                          </div>
                        </td>
                        <td className="px-6 py-4">
                          <div className="flex flex-col space-y-1">
                            <span className="text-secondary-900 dark:text-slate-100 font-extrabold text-xs">
                              {patient.gender} • {age} Yrs
                            </span>
                            <div className="flex items-center space-x-1 text-[11px] font-black">
                              <Droplets className="w-3.5 h-3.5 text-red-500 fill-red-500" />
                              <span className="text-red-600 dark:text-red-400">{patient.bloodGroup || '—'}</span>
                            </div>
                          </div>
                        </td>
                        <td className="px-6 py-4">
                          <p className="text-secondary-900 dark:text-white font-bold text-xs">
                            {patient.phone || 'No phone'}
                          </p>
                          <p
                            className="text-[11px] text-secondary-500 dark:text-slate-400 truncate max-w-[200px] mt-0.5"
                            title={patient.address || ''}
                          >
                            {patient.address || '—'} · {patient.insuranceProvider || 'Self-Pay'}
                          </p>
                        </td>
                        <td className="px-6 py-4">
                          <div className="flex items-center space-x-2 text-secondary-900 dark:text-slate-100 font-bold text-xs">
                            <Calendar className="w-4 h-4 text-primary-500" />
                            <span>{formatDateSafe(patient.createdAt)}</span>
                          </div>
                        </td>
                        <td className="px-6 py-4 text-right">
                          <div className="flex items-center justify-end space-x-1.5">
                            <button
                              type="button"
                              title="View patient chart"
                              aria-label={`View ${patient.firstName} ${patient.lastName}`}
                              onClick={() => openViewModal(patient)}
                              className="p-2 text-secondary-500 dark:text-slate-400 hover:text-primary-600 dark:hover:text-primary-400 transition-colors rounded-xl hover:bg-secondary-100 dark:hover:bg-slate-800 cursor-pointer"
                            >
                              <Eye className="w-4 h-4" />
                            </button>
                            {onEditClick && (
                              <button
                                type="button"
                                title="Edit patient"
                                aria-label={`Edit ${patient.firstName} ${patient.lastName}`}
                                onClick={() => onEditClick(patient)}
                                className="p-2 text-secondary-500 dark:text-slate-400 hover:text-blue-600 dark:hover:text-blue-400 transition-colors rounded-xl hover:bg-secondary-100 dark:hover:bg-slate-800 cursor-pointer"
                              >
                                <Edit2 className="w-4 h-4" />
                              </button>
                            )}
                            {canDelete && onDeleteClick && (
                              <button
                                type="button"
                                title="Delete patient"
                                aria-label={`Delete ${patient.firstName} ${patient.lastName}`}
                                onClick={() => onDeleteClick(patient)}
                                className="p-2 text-secondary-500 dark:text-slate-400 hover:text-red-600 dark:hover:text-red-400 transition-colors rounded-xl hover:bg-secondary-100 dark:hover:bg-slate-800 cursor-pointer"
                              >
                                <Trash2 className="w-4 h-4" />
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* Accurate Pagination Bar (shared by Card Grid & Table View) */}
      <div className="rounded-2xl border border-secondary-200/70 dark:border-slate-800 bg-white dark:bg-slate-900/70 px-5 py-3.5 flex flex-col sm:flex-row items-center justify-between gap-4 shadow-sm">
        <div className="flex items-center gap-3 flex-wrap">
          <p className="text-xs text-secondary-500 dark:text-slate-400 font-semibold">
            Showing{' '}
            <span className="font-extrabold text-secondary-900 dark:text-white">
              {rangeStart === 0 ? '0' : `${rangeStart}–${rangeEnd}`}
            </span>{' '}
            of{' '}
            <span className="font-extrabold text-secondary-900 dark:text-white">
              {totalCount.toLocaleString()}
            </span>{' '}
            patients
          </p>

          {onPageSizeChange && (
            <select
              aria-label="Patients per page"
              value={safePageSize}
              onChange={(e) => onPageSizeChange(Number(e.target.value))}
              className="bg-secondary-50 dark:bg-slate-950 border border-secondary-200 dark:border-slate-800 rounded-lg px-2.5 py-1 text-xs font-bold text-secondary-700 dark:text-slate-300 outline-none cursor-pointer"
            >
              <option value={12}>12 / page</option>
              <option value={20}>20 / page</option>
              <option value={40}>40 / page</option>
            </select>
          )}
        </div>

        <div className="flex items-center space-x-1.5">
          <Button
            variant="ghost"
            size="sm"
            aria-label="Previous page"
            className="p-2 rounded-xl"
            disabled={currentPage <= 1 || isLoading}
            onClick={() => onPageChange(Math.max(1, currentPage - 1))}
          >
            <ChevronLeft className="w-4 h-4" />
          </Button>

          <div className="flex items-center space-x-1">
            {getPageNumbers().map((page, index) => {
              if (page === '...') {
                return (
                  <span key={`ellipsis-${index}`} className="px-2 text-xs font-bold text-secondary-400">
                    ...
                  </span>
                );
              }
              return (
                <button
                  key={page}
                  type="button"
                  disabled={isLoading}
                  onClick={() => onPageChange(page)}
                  className={cn(
                    'min-w-8 h-8 px-2 rounded-xl text-xs font-bold transition-all cursor-pointer',
                    currentPage === page
                      ? 'bg-primary-600 text-white shadow-md'
                      : 'text-secondary-600 dark:text-slate-400 hover:bg-secondary-100 dark:hover:bg-slate-800'
                  )}
                >
                  {page}
                </button>
              );
            })}
          </div>

          <Button
            variant="ghost"
            size="sm"
            aria-label="Next page"
            className="p-2 rounded-xl"
            disabled={currentPage >= computedTotalPages || isLoading}
            onClick={() => onPageChange(Math.min(computedTotalPages, currentPage + 1))}
          >
            <ChevronRight className="w-4 h-4" />
          </Button>
        </div>
      </div>

      {/* Redesigned Patient Profile Detail Modal */}
      {isViewModalOpen && selectedPatient && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <div
            onClick={() => {
              setIsViewModalOpen(false);
              setSelectedPatient(null);
            }}
            className="fixed inset-0 bg-slate-950/60 backdrop-blur-md transition-opacity duration-300"
          />

          <Card className="w-full max-w-2xl border border-secondary-200/70 dark:border-slate-800 shadow-2xl relative z-10 overflow-hidden bg-white dark:bg-slate-950 rounded-3xl p-0 max-h-[90vh] flex flex-col">
            {/* Banner Header */}
            <div className="px-6 py-6 bg-gradient-to-r from-primary-600 via-primary-700 to-teal-800 relative flex items-center justify-between gap-4">
              <div className="flex items-center space-x-4 min-w-0">
                <div className="w-16 h-16 rounded-2xl bg-white/20 backdrop-blur-md border border-white/30 flex items-center justify-center text-white text-xl font-black shadow-inner shrink-0">
                  {getInitials(selectedPatient)}
                </div>
                <div className="min-w-0">
                  <h2 className="text-xl font-black text-white leading-tight truncate">
                    {selectedPatient.firstName || 'Patient'} {selectedPatient.lastName || ''}
                  </h2>
                  <p className="text-[11px] font-bold text-white/80 uppercase tracking-widest mt-1">
                    Patient Chart • ID #{selectedPatient.id?.slice(0, 8).toUpperCase()}
                  </p>
                </div>
              </div>

              <button
                type="button"
                aria-label="Close patient profile"
                onClick={() => {
                  setIsViewModalOpen(false);
                  setSelectedPatient(null);
                }}
                className="p-2 rounded-xl bg-black/15 hover:bg-black/25 transition-colors text-white cursor-pointer shrink-0"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-6 space-y-5 overflow-y-auto flex-1">
              {/* Quick Live Activity Metrics */}
              <div className="grid grid-cols-3 gap-3">
                <div className="p-3.5 rounded-2xl bg-red-50/70 dark:bg-red-950/30 border border-red-200/60 dark:border-red-900/50">
                  <p className="text-[10px] font-black uppercase tracking-wider text-red-600/80 dark:text-red-400">
                    Blood Group
                  </p>
                  <p className="text-lg font-black text-red-600 dark:text-red-400 mt-0.5 flex items-center gap-1.5">
                    <Droplets className="w-4 h-4 fill-current" />
                    {selectedPatient.bloodGroup || '—'}
                  </p>
                </div>
                <div className="p-3.5 rounded-2xl bg-blue-50/70 dark:bg-blue-950/30 border border-blue-200/60 dark:border-blue-900/50">
                  <p className="text-[10px] font-black uppercase tracking-wider text-blue-600/80 dark:text-blue-400">
                    Appointments
                  </p>
                  <p className="text-lg font-black text-blue-700 dark:text-blue-300 mt-0.5">
                    {patientHistory.loading ? '…' : patientHistory.appointments.length}
                  </p>
                </div>
                <div className="p-3.5 rounded-2xl bg-emerald-50/70 dark:bg-emerald-950/30 border border-emerald-200/60 dark:border-emerald-900/50">
                  <p className="text-[10px] font-black uppercase tracking-wider text-emerald-600/80 dark:text-emerald-400">
                    Medical Records
                  </p>
                  <p className="text-lg font-black text-emerald-700 dark:text-emerald-300 mt-0.5">
                    {patientHistory.loading ? '…' : patientHistory.records.length}
                  </p>
                </div>
              </div>

              {/* Demographics & Contact */}
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <div className="p-4 bg-secondary-50/70 dark:bg-slate-900/60 border border-secondary-200/60 dark:border-slate-800 rounded-2xl space-y-2.5">
                  <h4 className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest">
                    Demographics
                  </h4>
                  <div className="grid grid-cols-2 gap-3 text-xs">
                    <div>
                      <span className="text-[10px] text-secondary-400 font-bold block uppercase">Gender</span>
                      <span className="font-extrabold text-secondary-900 dark:text-slate-100">
                        {selectedPatient.gender}
                      </span>
                    </div>
                    <div>
                      <span className="text-[10px] text-secondary-400 font-bold block uppercase">Age</span>
                      <span className="font-extrabold text-secondary-900 dark:text-slate-100">
                        {calculateAge(selectedPatient)} Years
                      </span>
                    </div>
                    <div>
                      <span className="text-[10px] text-secondary-400 font-bold block uppercase">Date of Birth</span>
                      <span className="font-extrabold text-secondary-900 dark:text-slate-100">
                        {formatDateSafe(selectedPatient.dateOfBirth)}
                      </span>
                    </div>
                    <div>
                      <span className="text-[10px] text-secondary-400 font-bold block uppercase">Registered</span>
                      <span className="font-extrabold text-secondary-900 dark:text-slate-100">
                        {formatDateSafe(selectedPatient.createdAt)}
                      </span>
                    </div>
                  </div>
                </div>

                <div className="p-4 bg-secondary-50/70 dark:bg-slate-900/60 border border-secondary-200/60 dark:border-slate-800 rounded-2xl space-y-2.5 text-xs">
                  <h4 className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest">
                    Contact & Payer
                  </h4>
                  <div className="space-y-1.5 font-semibold text-secondary-700 dark:text-slate-300">
                    <div className="flex items-center gap-2">
                      <Phone className="w-3.5 h-3.5 text-secondary-400 shrink-0" />
                      <span>{selectedPatient.phone || 'No phone provided'}</span>
                    </div>
                    <div className="flex items-center gap-2">
                      <MapPin className="w-3.5 h-3.5 text-secondary-400 shrink-0" />
                      <span className="truncate">{selectedPatient.address || 'No address provided'}</span>
                    </div>
                    <div className="flex items-center gap-2">
                      <User className="w-3.5 h-3.5 text-secondary-400 shrink-0" />
                      <span className="truncate">
                        Emergency: {selectedPatient.emergencyContactName || 'None'}
                        {selectedPatient.emergencyContactPhone ? ` (${selectedPatient.emergencyContactPhone})` : ''}
                      </span>
                    </div>
                    <div className="flex items-center gap-2">
                      <ShieldCheck className="w-3.5 h-3.5 text-emerald-500 shrink-0" />
                      <span className="truncate">
                        {selectedPatient.insuranceProvider
                          ? `${selectedPatient.insuranceProvider}${
                              selectedPatient.insurancePolicyNumber
                                ? ` · #${selectedPatient.insurancePolicyNumber}`
                                : ''
                            }`
                          : 'Self-Pay'}
                      </span>
                    </div>
                  </div>
                </div>
              </div>

              {/* Recent Clinical Records Preview */}
              {!patientHistory.loading && patientHistory.records.length > 0 && (
                <div className="p-4 bg-secondary-50/70 dark:bg-slate-900/60 border border-secondary-200/60 dark:border-slate-800 rounded-2xl space-y-2">
                  <h4 className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest flex items-center gap-1.5">
                    <ClipboardList className="w-3.5 h-3.5 text-primary-500" />
                    Recent Clinical Notes
                  </h4>
                  <div className="space-y-2">
                    {patientHistory.records.slice(0, 2).map((rec) => (
                      <div
                        key={rec.id}
                        className="p-2.5 rounded-xl bg-white dark:bg-slate-950 border border-secondary-200/60 dark:border-slate-800 flex items-center justify-between gap-2 text-xs"
                      >
                        <div className="min-w-0">
                          <p className="font-bold text-secondary-900 dark:text-white truncate">{rec.diagnosis}</p>
                          <p className="text-[11px] text-secondary-500 dark:text-slate-400 truncate">
                            {rec.treatment || rec.symptoms}
                          </p>
                        </div>
                        <span className="text-[10px] font-bold text-secondary-400 shrink-0">
                          {formatDateSafe(rec.visitDate || rec.createdAt)}
                        </span>
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </div>

            {/* Footer buttons */}
            <div className="p-5 border-t border-secondary-200/70 dark:border-slate-800 flex flex-wrap items-center gap-3 bg-secondary-50/50 dark:bg-slate-900/40">
              <button
                type="button"
                onClick={() => {
                  setIsViewModalOpen(false);
                  setSelectedPatient(null);
                }}
                className="px-4 py-2.5 rounded-xl border border-secondary-200 dark:border-slate-800 hover:bg-secondary-100 dark:hover:bg-slate-800 text-xs font-bold text-secondary-700 dark:text-slate-300 transition-colors cursor-pointer"
              >
                Close
              </button>
              {onEditClick && (
                <button
                  type="button"
                  onClick={() => {
                    const target = selectedPatient;
                    setIsViewModalOpen(false);
                    setSelectedPatient(null);
                    onEditClick(target);
                  }}
                  className="px-4 py-2.5 rounded-xl border border-blue-200 dark:border-blue-900 bg-blue-50 dark:bg-blue-950/40 text-blue-700 dark:text-blue-300 text-xs font-extrabold hover:bg-blue-100 dark:hover:bg-blue-950/70 transition-colors cursor-pointer"
                >
                  Edit Profile
                </button>
              )}
              <button
                type="button"
                onClick={() => {
                  setIsViewModalOpen(false);
                  setSelectedPatient(null);
                  router.push('/medical-records');
                }}
                className="flex-1 py-2.5 px-4 rounded-xl bg-gradient-to-r from-primary-600 to-teal-600 hover:from-primary-500 hover:to-teal-500 text-xs font-extrabold text-white shadow-md shadow-primary-600/15 transition-all cursor-pointer"
              >
                Access Medical History
              </button>
            </div>
          </Card>
        </div>
      )}
    </div>
  );
};
