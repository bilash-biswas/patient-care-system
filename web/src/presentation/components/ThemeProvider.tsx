'use client';

import React, { createContext, useCallback, useContext, useEffect, useState } from 'react';

export type Theme = 'light' | 'dark';

export const THEME_SYNC_CHANNEL = 'patientcare-theme-sync';
export const THEME_MESSAGE_TYPE = 'patientcare:theme-change';

interface ThemeContextType {
  theme: Theme;
  isThemeReady: boolean;
  setThemeMode: (next: Theme) => void;
  toggleTheme: () => void;
}

const ThemeContext = createContext<ThemeContextType | undefined>(undefined);

function isValidTheme(value: unknown): value is Theme {
  return value === 'light' || value === 'dark';
}

export function applyThemeToDocument(targetDoc: Document, nextTheme: Theme): void {
  const root = targetDoc.documentElement;
  root.setAttribute('data-theme', nextTheme);
  if (nextTheme === 'dark') {
    root.classList.add('dark');
  } else {
    root.classList.remove('dark');
  }
  root.style.colorScheme = nextTheme;
}

function resolveInitialTheme(): Theme {
  if (typeof window === 'undefined') return 'light';
  try {
    const stored = window.localStorage.getItem('theme');
    if (isValidTheme(stored)) return stored;
  } catch {
    // ignore storage errors
  }

  try {
    if (window.parent && window.parent !== window) {
      const parentTheme = window.parent.document.documentElement.getAttribute('data-theme');
      if (isValidTheme(parentTheme)) return parentTheme;
      if (window.parent.document.documentElement.classList.contains('dark')) return 'dark';
    }
  } catch {
    // cross-origin parent, ignore
  }

  return 'light';
}

export const ThemeProvider = ({ children }: { children: React.ReactNode }) => {
  const [theme, setTheme] = useState<Theme>('light');
  const [isThemeReady, setIsThemeReady] = useState(false);

  const syncLocalTheme = useCallback((nextTheme: Theme) => {
    applyThemeToDocument(document, nextTheme);
    setTheme(nextTheme);
  }, []);

  useEffect(() => {
    const initial = resolveInitialTheme();
    applyThemeToDocument(document, initial);
    const initTimer = setTimeout(() => {
      setTheme(initial);
      setIsThemeReady(true);
    }, 0);

    // 1. Cross-tab / iframe / pop-out window sync via localStorage storage event
    const handleStorage = (event: StorageEvent) => {
      if (event.key === 'theme' && isValidTheme(event.newValue)) {
        syncLocalTheme(event.newValue);
      }
    };
    window.addEventListener('storage', handleStorage);

    // 2. Direct parent-to-iframe postMessage sync (DesktopSplitPane -> embedded iframe)
    const handleMessage = (event: MessageEvent) => {
      if (event.origin !== window.location.origin) return;
      const payload = event.data as { type?: string; theme?: unknown } | null;
      if (payload?.type === THEME_MESSAGE_TYPE && isValidTheme(payload.theme)) {
        syncLocalTheme(payload.theme);
      }
    };
    window.addEventListener('message', handleMessage);

    // 3. BroadcastChannel sync across all same-origin BrowserWindows & iframes
    let channel: BroadcastChannel | null = null;
    if (typeof BroadcastChannel !== 'undefined') {
      try {
        channel = new BroadcastChannel(THEME_SYNC_CHANNEL);
        channel.onmessage = (event: MessageEvent) => {
          const payload = event.data as { type?: string; theme?: unknown } | null;
          if (payload?.type === THEME_MESSAGE_TYPE && isValidTheme(payload.theme)) {
            syncLocalTheme(payload.theme);
          }
        };
      } catch {
        channel = null;
      }
    }

    return () => {
      clearTimeout(initTimer);
      window.removeEventListener('storage', handleStorage);
      window.removeEventListener('message', handleMessage);
      channel?.close();
    };
  }, [syncLocalTheme]);

  const setThemeMode = useCallback((newTheme: Theme) => {
    syncLocalTheme(newTheme);
    try {
      window.localStorage.setItem('theme', newTheme);
    } catch {
      // ignore storage errors
    }
    if (typeof BroadcastChannel !== 'undefined') {
      try {
        const ch = new BroadcastChannel(THEME_SYNC_CHANNEL);
        ch.postMessage({ type: THEME_MESSAGE_TYPE, theme: newTheme });
        ch.close();
      } catch {
        // ignore channel errors
      }
    }
  }, [syncLocalTheme]);

  const toggleTheme = useCallback(() => {
    setThemeMode(theme === 'light' ? 'dark' : 'light');
  }, [setThemeMode, theme]);

  return (
    <ThemeContext.Provider value={{ theme, isThemeReady, setThemeMode, toggleTheme }}>
      {children}
    </ThemeContext.Provider>
  );
};

export const useTheme = () => {
  const context = useContext(ThemeContext);
  if (!context) throw new Error('useTheme must be used within ThemeProvider');
  return context;
};

export const useOptionalTheme = () => useContext(ThemeContext);
