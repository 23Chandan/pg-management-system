(function () {
    'use strict';

    const STORAGE_KEY = 'pg_theme';
    const VALID_MODES = new Set(['light', 'dark', 'system']);

    function getStoredMode() {
        try {
            const val = localStorage.getItem(STORAGE_KEY);
            return VALID_MODES.has(val) ? val : 'system';
        } catch {
            return 'system';
        }
    }

    function resolveTheme(mode) {
        if (mode === 'dark') return 'dark';
        if (mode === 'light') return 'light';
        const prefersDark = window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches;
        return prefersDark ? 'dark' : 'light';
    }

    function syncToggleButtons(mode) {
        document.querySelectorAll('[data-theme-toggle] [data-theme-value]').forEach((btn) => {
            const isActive = btn.getAttribute('data-theme-value') === mode;
            btn.classList.toggle('active', isActive);
            btn.setAttribute('aria-pressed', isActive ? 'true' : 'false');
        });
    }

    function applyTheme(mode) {
        const normalized = VALID_MODES.has(mode) ? mode : 'system';
        const resolved = resolveTheme(normalized);

        document.documentElement.setAttribute('data-theme', resolved);
        document.documentElement.setAttribute('data-bs-theme', resolved);
        document.documentElement.setAttribute('data-theme-mode', normalized);

        const themeMeta = document.querySelector('meta[name="theme-color"]');
        if (themeMeta) {
            themeMeta.setAttribute('content', resolved === 'dark' ? '#0B1120' : '#4F46E5');
        }

        syncToggleButtons(normalized);
        window.dispatchEvent(new CustomEvent('pgms:themechange', {
            detail: { mode: normalized, resolved }
        }));
    }

    function setThemeMode(mode) {
        const normalized = VALID_MODES.has(mode) ? mode : 'system';
        try {
            localStorage.setItem(STORAGE_KEY, normalized);
        } catch {
            // Ignore storage errors in private browsing
        }
        applyTheme(normalized);
    }

    function initThemeControls() {
        applyTheme(getStoredMode());

        document.querySelectorAll('[data-theme-toggle]').forEach((group) => {
            group.addEventListener('click', (event) => {
                const btn = event.target.closest('[data-theme-value]');
                if (!btn) return;
                setThemeMode(btn.getAttribute('data-theme-value'));
            });
        });

        if (window.matchMedia) {
            const mediaQuery = window.matchMedia('(prefers-color-scheme: dark)');
            const onSystemChange = () => {
                if (getStoredMode() === 'system') {
                    applyTheme('system');
                }
            };
            if (typeof mediaQuery.addEventListener === 'function') {
                mediaQuery.addEventListener('change', onSystemChange);
            } else if (typeof mediaQuery.addListener === 'function') {
                mediaQuery.addListener(onSystemChange);
            }
        }
    }

    window.pgmsTheme = {
        getMode: getStoredMode,
        setMode: setThemeMode,
        getResolved: () => resolveTheme(getStoredMode())
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initThemeControls);
    } else {
        initThemeControls();
    }
})();
