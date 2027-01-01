(function () {
    'use strict';

    const IDLE_TIMEOUT_MS = 10 * 60 * 1000;      // 10 minutes
    const WARNING_AT_MS = 9 * 60 * 1000;         // 9 minutes (60s warning countdown)
    const KEEPALIVE_INTERVAL_MS = 60 * 1000; // 1 minute throttled sliding refresh
    const ACTIVITY_THROTTLE_MS = 1000;           // Throttle activity resets to once per second
    const STORAGE_ACTIVITY_KEY = 'pgms_last_activity_at';
    const STORAGE_LOGOUT_KEY = 'pgms_logged_out_at';

    const ACTIVITY_EVENTS = [
        'mousemove',
        'mousedown',
        'keydown',
        'scroll',
        'touchstart',
        'click'
    ];

    let lastActivityAt = Date.now();
    let lastActivityRecordedAt = 0;
    let lastKeepAliveAt = Date.now();
    let keepAliveInFlight = false;
    let warningShown = false;
    let loggingOut = false;
    let modalInstance = null;
    let modalEl = null;
    let countdownEl = null;
    let tickIntervalId = null;

    function ensureWarningModal() {
        if (modalEl) return modalEl;

        const existing = document.getElementById('idleSessionWarningModal');
        if (existing) {
            modalEl = existing;
            countdownEl = existing.querySelector('[data-idle-countdown]');
            return modalEl;
        }

        const wrapper = document.createElement('div');
        wrapper.innerHTML = `
            <div class="modal fade" id="idleSessionWarningModal" tabindex="-1"
                 data-bs-backdrop="static" data-bs-keyboard="false"
                 aria-labelledby="idleSessionWarningTitle" aria-hidden="true">
                <div class="modal-dialog modal-dialog-centered">
                    <div class="modal-content border-0 shadow-lg">
                        <div class="modal-header bg-warning-subtle border-bottom">
                            <h5 class="modal-title fw-bold d-flex align-items-center gap-2 text-dark" id="idleSessionWarningTitle">
                                <i class="bi bi-clock-history text-warning-emphasis"></i>
                                <span>Session Expiring Soon</span>
                            </h5>
                        </div>
                        <div class="modal-body py-4">
                            <p class="mb-2 text-dark">
                                You will be logged out in
                                <strong class="text-danger fs-5" data-idle-countdown>60</strong>
                                seconds due to inactivity.
                            </p>
                            <p class="small text-muted mb-0">
                                Click <strong>Stay Logged In</strong> to extend your session for another 10 minutes.
                            </p>
                        </div>
                        <div class="modal-footer bg-light border-top">
                            <button type="button" class="btn btn-outline-secondary btn-sm" data-idle-logout-now>
                                Sign Out Now
                            </button>
                            <button type="button" class="btn btn-primary btn-sm px-3 fw-semibold" data-idle-stay-btn>
                                <i class="bi bi-shield-check me-1"></i>Stay Logged In
                            </button>
                        </div>
                    </div>
                </div>
            </div>
        `.trim();

        modalEl = wrapper.firstElementChild;
        document.body.appendChild(modalEl);
        countdownEl = modalEl.querySelector('[data-idle-countdown]');

        const stayBtn = modalEl.querySelector('[data-idle-stay-btn]');
        if (stayBtn) {
            stayBtn.addEventListener('click', () => {
                stayLoggedIn();
            });
        }

        const logoutNowBtn = modalEl.querySelector('[data-idle-logout-now]');
        if (logoutNowBtn) {
            logoutNowBtn.addEventListener('click', () => {
                triggerLogout('manual');
            });
        }

        if (window.bootstrap && window.bootstrap.Modal) {
            modalInstance = window.bootstrap.Modal.getOrCreateInstance(modalEl, {
                backdrop: 'static',
                keyboard: false
            });
        }

        return modalEl;
    }

    function showWarningModal(secondsLeft) {
        ensureWarningModal();
        updateCountdownDisplay(secondsLeft);
        if (!warningShown) {
            warningShown = true;
            if (modalInstance) {
                modalInstance.show();
            } else if (modalEl) {
                modalEl.classList.add('show');
                modalEl.style.display = 'block';
            }
        }
    }

    function hideWarningModal() {
        if (!warningShown) return;
        warningShown = false;
        if (modalInstance) {
            modalInstance.hide();
        } else if (modalEl) {
            modalEl.classList.remove('show');
            modalEl.style.display = 'none';
        }
    }

    function updateCountdownDisplay(secondsLeft) {
        if (countdownEl) {
            countdownEl.textContent = String(Math.max(0, secondsLeft));
        }
    }

    function syncActivityToStorage(timestamp) {
        try {
            localStorage.setItem(STORAGE_ACTIVITY_KEY, String(timestamp));
        } catch {
            // Ignore storage quota/private mode errors
        }
    }

    async function sendKeepAlive(force) {
        if (loggingOut || keepAliveInFlight) return;
        const now = Date.now();
        if (!force && (now - lastKeepAliveAt < KEEPALIVE_INTERVAL_MS)) return;
        if (!force && (now - lastActivityAt >= WARNING_AT_MS)) return;

        keepAliveInFlight = true;
        try {
            const resp = await fetch('/session/keepalive', {
                method: 'POST',
                credentials: 'same-origin',
                headers: {
                    'Content-Type': 'application/json',
                    'Accept': 'application/json'
                }
            });

            if (resp.status === 401) {
                redirectToExpiredLogin();
                return;
            }

            if (resp.ok) {
                lastKeepAliveAt = Date.now();
            }
        } catch {
            // Transient network error; next interval will retry
        } finally {
            keepAliveInFlight = false;
        }
    }

    async function stayLoggedIn() {
        const now = Date.now();
        lastActivityAt = now;
        lastActivityRecordedAt = now;
        syncActivityToStorage(now);
        hideWarningModal();
        await sendKeepAlive(true);
    }

    function redirectToExpiredLogin() {
        if (loggingOut) return;
        loggingOut = true;
        if (tickIntervalId) {
            clearInterval(tickIntervalId);
            tickIntervalId = null;
        }
        window.location.href = '/login?msg=session_expired';
    }

    async function triggerLogout(reason) {
        if (loggingOut) return;
        loggingOut = true;

        if (tickIntervalId) {
            clearInterval(tickIntervalId);
            tickIntervalId = null;
        }

        try {
            localStorage.setItem(STORAGE_LOGOUT_KEY, String(Date.now()));
        } catch {
            // Ignore storage errors
        }

        const isTimeout = reason === 'timeout' || reason === 'idle';
        const logoutUrl = isTimeout ? '/logout?reason=idle' : '/logout';
        const fallbackLogin = isTimeout ? '/login?reason=idle' : '/login?msg=logged_out';

        try {
            const resp = await fetch(logoutUrl, {
                method: 'POST',
                credentials: 'same-origin',
                keepalive: true,
                headers: {
                    'Accept': 'application/json'
                }
            });
            if (resp.ok) {
                const data = await resp.json().catch(() => null);
                if (data && data.redirectTo) {
                    window.location.href = data.redirectTo;
                    return;
                }
            }
        } catch {
            // Fallback to direct login redirect below
        }

        window.location.href = fallbackLogin;
    }

    function onUserActivity() {
        if (loggingOut || warningShown) return;

        const now = Date.now();
        if (now - lastActivityRecordedAt < ACTIVITY_THROTTLE_MS) {
            return;
        }

        lastActivityRecordedAt = now;
        lastActivityAt = now;
        syncActivityToStorage(now);

        if (now - lastKeepAliveAt >= KEEPALIVE_INTERVAL_MS) {
            sendKeepAlive(false);
        }
    }

    function checkIdleState() {
        if (loggingOut) return;

        const now = Date.now();
        const elapsed = now - lastActivityAt;

        if (elapsed >= IDLE_TIMEOUT_MS) {
            triggerLogout('timeout');
            return;
        }

        if (elapsed >= WARNING_AT_MS) {
            const remainingMs = IDLE_TIMEOUT_MS - elapsed;
            const secondsLeft = Math.ceil(remainingMs / 1000);
            showWarningModal(secondsLeft);
            return;
        }

        if (warningShown) {
            hideWarningModal();
        }

        // Background sliding keep-alive every 4 minutes while user is active
        if (now - lastKeepAliveAt >= KEEPALIVE_INTERVAL_MS && elapsed < KEEPALIVE_INTERVAL_MS) {
            sendKeepAlive(false);
        }
    }

    function init() {
        const now = Date.now();
        lastActivityAt = now;
        lastActivityRecordedAt = now;
        lastKeepAliveAt = now;
        syncActivityToStorage(now);

        ACTIVITY_EVENTS.forEach((evt) => {
            window.addEventListener(evt, onUserActivity, { passive: true });
        });

        document.addEventListener('visibilitychange', () => {
            if (!document.hidden) {
                checkIdleState();
            }
        });

        window.addEventListener('storage', (event) => {
            if (event.key === STORAGE_LOGOUT_KEY && event.newValue) {
                redirectToExpiredLogin();
                return;
            }
            if (event.key === STORAGE_ACTIVITY_KEY && event.newValue) {
                const ts = Number(event.newValue);
                if (Number.isFinite(ts) && ts > lastActivityAt) {
                    lastActivityAt = ts;
                    if (Date.now() - lastActivityAt < WARNING_AT_MS) {
                        hideWarningModal();
                    }
                }
            }
        });

        tickIntervalId = setInterval(checkIdleState, 1000);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
