'use client';

import React, { useState } from 'react';
import { patientApi } from '@/core/api';
import { Patient } from '@/domain/entities';
import { Button } from './Button';
import { X, User, Calendar, MapPin, Phone, Droplets, ShieldCheck, AlertCircle } from 'lucide-react';

interface AddPatientModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSuccess: () => void;
  patientToEdit?: Patient | null;
}

function toDateInputValue(iso?: string): string {
  if (!iso) return '';
  const match = iso.match(/^(\d{4}-\d{2}-\d{2})/);
  return match ? match[1] : '';
}

export const AddPatientModal = ({
  isOpen,
  onClose,
  onSuccess,
  patientToEdit = null,
}: AddPatientModalProps) => {
  const isEdit = Boolean(patientToEdit);
  const [formData, setFormData] = useState(() => ({
    firstName: patientToEdit?.firstName || '',
    lastName: patientToEdit?.lastName || '',
    gender: patientToEdit?.gender || 'Male',
    dateOfBirth: toDateInputValue(patientToEdit?.dateOfBirth),
    bloodGroup: patientToEdit?.bloodGroup || 'O+',
    address: patientToEdit?.address || '',
    phone: patientToEdit?.phone || '',
    emergencyContactName: patientToEdit?.emergencyContactName || '',
    emergencyContactPhone: patientToEdit?.emergencyContactPhone || '',
    insuranceProvider: patientToEdit?.insuranceProvider || '',
    insurancePolicyNumber: patientToEdit?.insurancePolicyNumber || '',
  }));
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMsg(null);
    setIsSubmitting(true);
    try {
      const payload = {
        firstName: formData.firstName.trim(),
        lastName: formData.lastName.trim(),
        gender: formData.gender,
        dateOfBirth: formData.dateOfBirth ? `${formData.dateOfBirth}T00:00:00Z` : undefined,
        bloodGroup: formData.bloodGroup || undefined,
        address: formData.address.trim() || undefined,
        phone: formData.phone.trim() || undefined,
        emergencyContactName: formData.emergencyContactName.trim() || undefined,
        emergencyContactPhone: formData.emergencyContactPhone.trim() || undefined,
        insuranceProvider: formData.insuranceProvider.trim() || undefined,
        insurancePolicyNumber: formData.insurancePolicyNumber.trim() || undefined,
      };
      if (isEdit && patientToEdit) {
        await patientApi.update(patientToEdit.id, payload);
      } else {
        await patientApi.create(payload);
      }
      onSuccess();
      onClose();
    } catch (err: unknown) {
      const apiErr = err as { response?: { data?: { message?: string } }; message?: string };
      setErrorMsg(apiErr?.response?.data?.message || apiErr?.message || 'Failed to save patient');
    } finally {
      setIsSubmitting(false);
    }
  };

  if (!isOpen) return null;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4 sm:p-6">
      <div
        className="absolute inset-0 bg-slate-950/60 backdrop-blur-md transition-opacity duration-300"
        onClick={onClose}
      />

      <div className="relative w-full max-w-2xl bg-white dark:bg-slate-950 border border-secondary-200/70 dark:border-slate-800 rounded-3xl shadow-2xl overflow-hidden flex flex-col max-h-[90vh]">
        {/* Header */}
        <div className="px-7 py-5 bg-gradient-to-r from-primary-600 via-primary-700 to-teal-800 flex items-center justify-between text-white">
          <div>
            <h2 className="text-lg font-black tracking-tight">
              {isEdit ? 'Edit Patient Profile' : 'Add New Patient'}
            </h2>
            <p className="text-xs text-white/80 font-medium mt-0.5">
              {isEdit
                ? 'Update patient demographics, emergency contact, and insurance metadata.'
                : "Register the patient's personal, contact, and medical information."}
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label="Close patient modal"
            className="p-2 hover:bg-white/15 text-white rounded-xl transition-colors cursor-pointer"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        {/* Form Body */}
        <div className="p-7 overflow-y-auto flex-1">
          {errorMsg && (
            <div className="mb-5 p-3.5 rounded-xl bg-red-50 dark:bg-red-950/40 border border-red-200 dark:border-red-900/60 text-red-700 dark:text-red-300 text-xs font-bold flex items-center gap-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{errorMsg}</span>
            </div>
          )}

          <form id="add-patient-form" onSubmit={handleSubmit} className="space-y-5">
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  First Name *
                </label>
                <div className="relative group">
                  <User className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-secondary-400 group-focus-within:text-primary-500 transition-colors" />
                  <input
                    type="text"
                    required
                    placeholder="e.g. Elena"
                    className="input-field w-full !pl-9 text-xs"
                    value={formData.firstName}
                    onChange={(e) => setFormData({ ...formData, firstName: e.target.value })}
                  />
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Last Name *
                </label>
                <div className="relative group">
                  <User className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-secondary-400 group-focus-within:text-primary-500 transition-colors" />
                  <input
                    type="text"
                    required
                    placeholder="e.g. Vance"
                    className="input-field w-full !pl-9 text-xs"
                    value={formData.lastName}
                    onChange={(e) => setFormData({ ...formData, lastName: e.target.value })}
                  />
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Gender *
                </label>
                <select
                  className="input-field w-full text-xs cursor-pointer"
                  value={formData.gender}
                  onChange={(e) => setFormData({ ...formData, gender: e.target.value })}
                >
                  <option value="Male">Male</option>
                  <option value="Female">Female</option>
                  <option value="Other">Other</option>
                </select>
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Date of Birth *
                </label>
                <div className="relative group">
                  <Calendar className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-secondary-400 group-focus-within:text-primary-500 transition-colors" />
                  <input
                    type="date"
                    required
                    className="input-field w-full !pl-9 text-xs cursor-pointer"
                    value={formData.dateOfBirth}
                    onChange={(e) => setFormData({ ...formData, dateOfBirth: e.target.value })}
                  />
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Blood Group
                </label>
                <div className="relative group">
                  <Droplets className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-red-500" />
                  <select
                    className="input-field w-full !pl-9 text-xs cursor-pointer"
                    value={formData.bloodGroup}
                    onChange={(e) => setFormData({ ...formData, bloodGroup: e.target.value })}
                  >
                    {['A+', 'A-', 'B+', 'B-', 'AB+', 'AB-', 'O+', 'O-'].map((bg) => (
                      <option key={bg} value={bg}>
                        {bg}
                      </option>
                    ))}
                  </select>
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Phone Number
                </label>
                <div className="relative group">
                  <Phone className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-secondary-400 group-focus-within:text-primary-500 transition-colors" />
                  <input
                    type="tel"
                    placeholder="e.g. +1 (555) 234-5678"
                    className="input-field w-full !pl-9 text-xs"
                    value={formData.phone}
                    onChange={(e) => setFormData({ ...formData, phone: e.target.value })}
                  />
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Emergency Contact Name
                </label>
                <input
                  type="text"
                  placeholder="e.g. Jordan Vance"
                  className="input-field w-full text-xs"
                  value={formData.emergencyContactName}
                  onChange={(e) => setFormData({ ...formData, emergencyContactName: e.target.value })}
                />
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Emergency Phone
                </label>
                <input
                  type="tel"
                  placeholder="e.g. +1 (555) 999-0100"
                  className="input-field w-full text-xs"
                  value={formData.emergencyContactPhone}
                  onChange={(e) => setFormData({ ...formData, emergencyContactPhone: e.target.value })}
                />
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Insurance Provider
                </label>
                <div className="relative group">
                  <ShieldCheck className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-secondary-400 group-focus-within:text-primary-500 transition-colors" />
                  <input
                    type="text"
                    placeholder="e.g. BlueCross Health"
                    className="input-field w-full !pl-9 text-xs"
                    value={formData.insuranceProvider}
                    onChange={(e) => setFormData({ ...formData, insuranceProvider: e.target.value })}
                  />
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                  Policy Number
                </label>
                <input
                  type="text"
                  placeholder="e.g. BC-2026-99401"
                  className="input-field w-full text-xs"
                  value={formData.insurancePolicyNumber}
                  onChange={(e) => setFormData({ ...formData, insurancePolicyNumber: e.target.value })}
                />
              </div>
            </div>

            <div className="space-y-1.5">
              <label className="text-[10px] font-black text-secondary-500 dark:text-slate-400 uppercase tracking-widest block">
                Address
              </label>
              <div className="relative group">
                <MapPin className="absolute left-3 top-3.5 w-4 h-4 text-secondary-400 group-focus-within:text-primary-500 transition-colors" />
                <textarea
                  rows={2}
                  placeholder="Street Address, City, Zip Code..."
                  className="input-field w-full !pl-9 resize-none text-xs"
                  value={formData.address}
                  onChange={(e) => setFormData({ ...formData, address: e.target.value })}
                />
              </div>
            </div>
          </form>
        </div>

        {/* Footer */}
        <div className="px-7 py-4 border-t border-secondary-200/70 dark:border-slate-800 bg-secondary-50/40 dark:bg-slate-900/40 flex justify-end gap-3">
          <Button
            type="button"
            variant="outline"
            onClick={onClose}
            className="rounded-xl py-2.5 px-4 font-bold text-xs"
          >
            Cancel
          </Button>
          <Button
            type="submit"
            form="add-patient-form"
            isLoading={isSubmitting}
            className="rounded-xl py-2.5 px-5 font-extrabold text-xs shadow-md shadow-primary-600/15"
          >
            {isEdit ? 'Update Patient' : 'Save Patient'}
          </Button>
        </div>
      </div>
    </div>
  );
};
