'use client';

import React, { useState } from 'react';
import { Appointment } from '@/domain/entities';
import { Card } from './Card';
import { Button } from './Button';
import { Calendar, Clock, User, CheckCircle2, XCircle, MoreVertical, CreditCard } from 'lucide-react';
import { cn } from './Button';
import { motion } from 'framer-motion';
import { useRouter } from 'next/navigation';
import api from '@/core/api';
import { useAppSelector } from '@/presentation/store/hooks';

const formatTimeTo12Hour = (time24: string) => {
  if (!time24) return '';
  const [hoursStr, minutesStr] = time24.split(':');
  const hours = parseInt(hoursStr, 10);
  if (isNaN(hours)) return time24;
  const ampm = hours >= 12 ? 'PM' : 'AM';
  const hours12 = hours % 12 || 12;
  return `${hours12}:${minutesStr} ${ampm}`;
};

interface AppointmentListProps {
  appointments: Appointment[];
  isLoading: boolean;
  onStatusUpdate: (id: string, status: string) => void;
}

export const AppointmentList = ({ appointments, isLoading, onStatusUpdate }: AppointmentListProps) => {
  const router = useRouter();
  const { user } = useAppSelector((state) => state.auth);
  const [downloadingId, setDownloadingId] = useState<string | null>(null);

  const isPatient = user?.role === 'Patient';

  const handleDownloadCalendar = async (appointmentId: string) => {
    setDownloadingId(appointmentId);
    try {
      const response = await api.get(`/Appointments/${appointmentId}/calendar`, {
        responseType: 'blob',
      });
      const blob = new Blob([response.data], { type: 'text/calendar;charset=utf-8' });
      const url = window.URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `appointment-${appointmentId.slice(0, 8)}.ics`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      window.URL.revokeObjectURL(url);
    } catch (err) {
      console.error('Error downloading calendar invite:', err);
      alert('Could not download calendar invite.');
    } finally {
      setDownloadingId(null);
    }
  };

  const getStatusColor = (status: string) => {
    switch (status) {
      case 'Scheduled': return 'text-sky-700 bg-sky-50 dark:bg-sky-950/20 dark:text-sky-400 border border-sky-200/30';
      case 'Completed': return 'text-emerald-700 bg-emerald-50 dark:bg-emerald-950/20 dark:text-emerald-400 border border-emerald-200/30';
      case 'Cancelled': return 'text-red-700 bg-red-50 dark:bg-red-950/20 dark:text-red-400 border border-red-200/30';
      case 'NoShow': return 'text-amber-700 bg-amber-50 dark:bg-amber-950/20 dark:text-amber-400 border border-amber-200/30';
      case 'PendingPayment': return 'text-amber-700 bg-amber-50 dark:bg-amber-950/20 dark:text-amber-400 border border-amber-200/30';
      default: return 'text-secondary-750 bg-secondary-50 dark:bg-slate-900/40 dark:text-secondary-400';
    }
  };

  return (
    <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-6">
      {isLoading ? (
        [...Array(6)].map((_, i) => (
          <Card key={i} className="animate-shimmer border-none h-56 rounded-2xl bg-slate-100 dark:bg-slate-900/30">
            <div className="h-full w-full" />
          </Card>
        ))
      ) : appointments.length === 0 ? (
        <div className="col-span-full py-20 text-center text-secondary-500 bg-white/40 dark:bg-slate-900/20 backdrop-blur-md rounded-3xl border border-secondary-200/20 dark:border-slate-850">
          <Calendar className="w-12 h-12 mx-auto mb-4 opacity-20 text-secondary-400" />
          <p className="text-lg font-black tracking-tight text-secondary-900 dark:text-white">No Appointments Scheduled</p>
          <p className="mt-2 text-xs font-semibold text-secondary-400">You are all caught up for now!</p>
        </div>
      ) : (
        appointments.map((appointment, index) => (
          <motion.div
            key={appointment.id}
            initial={{ opacity: 0, y: 15 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ delay: index * 0.04 }}
          >
            <Card className="hover:shadow-xl hover:-translate-y-1 transition-all duration-300 border-none glass-card group overflow-hidden p-6 relative">
              <div className="flex justify-between items-start mb-5 relative z-10">
                <span className={cn('px-3 py-1 rounded-full text-[10px] font-extrabold uppercase tracking-wider', getStatusColor(appointment.status))}>
                  {appointment.status}
                </span>
                <button className="p-2.5 hover:bg-secondary-100 dark:hover:bg-slate-800 text-secondary-400 hover:text-secondary-900 dark:hover:text-white rounded-xl transition-colors cursor-pointer">
                  <MoreVertical className="w-4 h-4" />
                </button>
              </div>

              <div className="space-y-5 relative z-10">
                <div className="flex items-center space-x-3.5">
                  <div className="w-11 h-11 rounded-2xl bg-gradient-to-br from-primary-500/10 to-teal-500/5 dark:from-primary-500/20 dark:to-teal-500/10 flex items-center justify-center text-primary-650 dark:text-primary-400 font-extrabold border border-primary-500/10 shadow-sm text-sm">
                    {appointment.patientName?.[0] || 'P'}
                  </div>
                  <div>
                    <p className="text-sm font-extrabold text-secondary-900 dark:text-white leading-snug">{appointment.patientName || 'Patient'}</p>
                    <p className="text-[10px] text-secondary-450 font-bold mt-0.5 tracking-wide">Reason: {appointment.reason}</p>
                  </div>
                </div>

                <div className="grid grid-cols-2 gap-4 py-3 border-y border-secondary-100/50 dark:border-slate-800/40 text-xs font-semibold">
                  <div className="flex items-center text-secondary-650 dark:text-slate-350">
                    <Calendar className="w-4 h-4 mr-2.5 text-primary-500 shrink-0" />
                    {new Date(appointment.appointmentDate).toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' })}
                  </div>
                  <div className="flex items-center text-secondary-650 dark:text-slate-350">
                    <Clock className="w-4 h-4 mr-2.5 text-primary-500 shrink-0" />
                    {formatTimeTo12Hour(appointment.startTime)} - {formatTimeTo12Hour(appointment.endTime)}
                  </div>
                </div>

                <div className="flex items-center text-[10px] font-bold uppercase tracking-wider text-secondary-400">
                  <User className="w-3.5 h-3.5 mr-2" />
                  Dr. {appointment.doctorName || 'General Staff'}
                </div>

                {appointment.status === 'Scheduled' && (
                  <div className="space-y-3 pt-3 border-t border-secondary-100/50 dark:border-slate-800/40 mt-1">
                    <div className="flex gap-2.5">
                      {!isPatient && (
                        <Button 
                          variant="outline" 
                          size="sm" 
                          className="flex-1 rounded-xl text-emerald-600 dark:text-emerald-400 border-emerald-100 dark:border-emerald-950/20 hover:bg-emerald-50 dark:hover:bg-emerald-950/20 font-bold py-2 text-xs"
                          onClick={() => onStatusUpdate(appointment.id, 'Completed')}
                        >
                          <CheckCircle2 className="w-4 h-4 mr-2 shrink-0" />
                          Complete
                        </Button>
                      )}
                      <Button 
                        variant="outline" 
                        size="sm" 
                        className="flex-1 rounded-xl text-red-650 dark:text-red-400 border-red-100 dark:border-red-950/20 hover:bg-red-50 dark:hover:bg-red-950/20 font-bold py-2 text-xs"
                        onClick={() => onStatusUpdate(appointment.id, 'Cancelled')}
                      >
                        <XCircle className="w-4 h-4 mr-2 shrink-0" />
                        Cancel
                      </Button>
                    </div>
                    <Button 
                      variant="outline" 
                      size="sm" 
                      className="w-full rounded-xl text-primary-600 dark:text-primary-400 border-primary-100 dark:border-primary-950/20 hover:bg-primary-50 dark:hover:bg-primary-950/20 font-bold py-2 text-xs"
                      onClick={() => handleDownloadCalendar(appointment.id)}
                      isLoading={downloadingId === appointment.id}
                    >
                      <Calendar className="w-4 h-4 mr-2 shrink-0" />
                      Add to Calendar
                    </Button>
                  </div>
                )}

                {appointment.status === 'PendingPayment' && (
                  <div className="space-y-3 pt-3 border-t border-secondary-100/50 dark:border-slate-800/40 mt-1">
                    <Button 
                      variant="primary" 
                      size="sm" 
                      className="w-full rounded-xl font-bold py-2.5 text-xs bg-amber-600 hover:bg-amber-700 text-white flex items-center justify-center border-none shadow-sm"
                      onClick={() => router.push('/billing')}
                    >
                      <CreditCard className="w-4 h-4 mr-2 shrink-0" />
                      Go to Billing to Confirm
                    </Button>
                  </div>
                )}
              </div>
            </Card>
          </motion.div>
        ))
      )}
    </div>
  );
};
