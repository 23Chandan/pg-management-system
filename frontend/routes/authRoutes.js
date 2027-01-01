const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const {
    TOKEN_COOKIE,
    ADMIN_OWNER_COOKIE,
    cookieOptions,
    clearCookieOptions,
    getDashboardPathForRole,
    noCacheProtectedRoutes,
    handleApiUnauthorized,
    requireAuth
} = require('../middleware/authMiddleware');
const { setFlash, setPaidReceipt } = require('../middleware/flash');
const { createAuthOtpLimiter } = require('../middleware/rateLimiters');
const { getGoogleMapsPgListings } = require('../services/googleMapsPgService');

const router = express.Router();
const loginLimiter = createAuthOtpLimiter({ max: 5, windowMs: 60 * 1000, redirectTo: '/login' });
const SLIDING_COOKIE_MS = 12 * 60 * 60 * 1000; // 12h cookie ceiling; 10m idle enforced by server + idle-timeout.js

router.get('/', noCacheProtectedRoutes, async (req, res) => {
    if (req.user) {
        return res.redirect(getDashboardPathForRole(req.user.role));
    }

    const search = String(req.query.search || '').trim();
    const pgType = String(req.query.pgType || 'All').trim();
    const maxRentRaw = String(req.query.maxRent || '').trim();
    const maxRent = maxRentRaw && Number(maxRentRaw) > 0 ? Number(maxRentRaw) : null;

    try {
        const api = createApiClient();
        const [{ data }, mapsListings] = await Promise.all([
            api.get('/api/public/pgs', {
                params: {
                    ...(search ? { search } : {}),
                    ...(pgType && pgType !== 'All' ? { pgType } : {}),
                    ...(maxRent ? { maxRent } : {})
                }
            }).catch(() => ({ data: [] })),
            getGoogleMapsPgListings({ search, pgType, maxRent }).catch(() => [])
        ]);

        const partnerListings = Array.isArray(data)
            ? data.map((pg) => ({ ...pg, listingType: 'Partner' }))
            : [];
        const partnerNames = new Set(partnerListings.map((p) => String(p.name || '').trim().toLowerCase()));
        const externalListings = (mapsListings || []).filter((m) => !partnerNames.has(String(m.name || '').trim().toLowerCase()));

        return res.render('public/landing', {
            title: 'Find Your Next PG Stay',
            listings: [...partnerListings, ...externalListings],
            filters: { search, pgType, maxRent: maxRentRaw }
        });
    } catch (err) {
        const mapsListings = await getGoogleMapsPgListings({ search, pgType, maxRent }).catch(() => []);
        return res.render('public/landing', {
            title: 'Find Your Next PG Stay',
            listings: mapsListings,
            filters: { search, pgType, maxRent: maxRentRaw }
        });
    }
});

router.get('/login', noCacheProtectedRoutes, (req, res) => {
    if (req.user) {
        return res.redirect(getDashboardPathForRole(req.user.role));
    }
    const msg = String(req.query.msg || '').trim();
    const reason = String(req.query.reason || '').trim().toLowerCase();
    let statusBanner = null;
    if (msg === 'logged_out') {
        statusBanner = {
            type: 'info',
            message: 'You have been logged out securely. Please sign in again.'
        };
    } else if (msg === 'session_expired' || reason === 'idle') {
        statusBanner = {
            type: 'warning',
            message: 'You were logged out due to 10 minutes of inactivity.'
        };
    }
    return res.render('auth/login', { title: 'Sign In', statusBanner });
});

router.post('/login', noCacheProtectedRoutes, loginLimiter, async (req, res) => {
    const email = String(req.body.email || '').trim();
    const password = String(req.body.password || '');

    if (!email || !password) {
        setFlash(res, 'danger', 'Email and password are required.');
        return res.redirect('/login');
    }

    try {
        const api = createApiClient();
        const { data } = await api.post('/api/auth/login', { email, password }, { timeout: 25000 });

        res.cookie(TOKEN_COOKIE, data.token, cookieOptions(SLIDING_COOKIE_MS));
        res.clearCookie(ADMIN_OWNER_COOKIE, clearCookieOptions());

        setFlash(res, 'success', `Welcome back, ${data.user.fullName}!`);
        return res.redirect(getDashboardPathForRole(data.user.role));
    } catch (err) {
        if (req.user) {
            return res.redirect(getDashboardPathForRole(req.user.role));
        }
        setFlash(res, 'danger', extractApiError(err, 'Invalid email or password.'));
        return res.redirect('/login');
    }
});

async function handleLogout(req, res) {
    const token = req.authToken || req.cookies?.[TOKEN_COOKIE];
    if (token) {
        try {
            const api = createApiClient(token, req.selectedOwnerId);
            await api.post('/api/auth/logout');
        } catch {
            // Complete cookie clearing and redirect even if token already expired or API is unreachable
        }
    }

    res.clearCookie(TOKEN_COOKIE, clearCookieOptions());
    res.clearCookie(ADMIN_OWNER_COOKIE, clearCookieOptions());

    const reason = String(req.query.reason || req.body?.reason || '').trim().toLowerCase();
    const redirectTarget = (reason === 'timeout' || reason === 'idle')
        ? '/login?reason=idle'
        : '/login?msg=logged_out';

    if (req.headers.accept?.includes('application/json') || req.xhr) {
        return res.json({ ok: true, redirectTo: redirectTarget });
    }
    return res.redirect(redirectTarget);
}

router.post('/logout', noCacheProtectedRoutes, handleLogout);

router.post('/session/keepalive', noCacheProtectedRoutes, requireAuth, async (req, res) => {
    try {
        const api = createApiClient(req.authToken, req.selectedOwnerId);
        const { data } = await api.post('/api/auth/refresh');

        res.cookie(TOKEN_COOKIE, data.token, cookieOptions(SLIDING_COOKIE_MS));
        if (req.cookies?.[ADMIN_OWNER_COOKIE]) {
            res.cookie(ADMIN_OWNER_COOKIE, String(req.cookies[ADMIN_OWNER_COOKIE]), cookieOptions(SLIDING_COOKIE_MS));
        }

        return res.json({
            ok: true,
            expiresAt: data.expiresAt
        });
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        return res.status(err.response?.status || 500).json({
            message: extractApiError(err, 'Unable to refresh session.')
        });
    }
});

router.get('/payments/cashfree-link/return', async (req, res) => {
    const linkId = String(req.query.link_id || req.query.linkId || '').trim();
    if (!linkId) {
        if (req.user) {
            setFlash(res, 'danger', 'Cashfree return callback is missing link_id.');
            return res.redirect(getDashboardPathForRole(req.user.role));
        }
        return res.status(400).render('payment-return', {
            title: 'Payment Status',
            error: 'Missing Cashfree payment link ID.',
            result: null
        });
    }

    try {
        const api = createApiClient();
        const { data } = await api.post('/api/onboarding-payments/cashfree/sync-return', { linkId });

        if (req.user) {
            if (data.resultStatus === 'paid' || data.resultStatus === 'already_paid') {
                setPaidReceipt(res, data.payment);
                setFlash(
                    res,
                    'success',
                    `Payment Successful! Verified (${data.payment.transactionId || linkId}).`
                );
            } else {
                setFlash(
                    res,
                    'warning',
                    `Cashfree payment link ${linkId} status is ${data.cashfreeLinkStatus || 'ACTIVE'}.`
                );
            }
            const target = req.user.role === 'Guest'
                ? '/guest'
                : `${getDashboardPathForRole(req.user.role)}?tab=payments`;
            return res.redirect(target);
        }

        return res.render('payment-return', {
            title: 'Cashfree Payment Verification',
            error: null,
            linkId,
            result: data
        });
    } catch (err) {
        const msg = extractApiError(err, 'Unable to verify Cashfree payment status.');
        if (req.user) {
            setFlash(res, 'danger', msg);
            return res.redirect(getDashboardPathForRole(req.user.role));
        }
        return res.status(400).render('payment-return', {
            title: 'Cashfree Payment Verification',
            error: msg,
            linkId,
            result: null
        });
    }
});

router.post('/register-owner', noCacheProtectedRoutes, loginLimiter, async (req, res) => {
    const fullName = String(req.body.fullName || '').trim();
    const email = String(req.body.email || '').trim();
    const phone = String(req.body.phone || '').trim();
    const password = String(req.body.password || '');

    if (!fullName || !email || !phone || password.trim().length < 6) {
        setFlash(res, 'danger', 'Full name, valid email, mobile number, and password (min 6 chars) are required.');
        return res.redirect('/login');
    }

    try {
        const api = createApiClient();
        const { data } = await api.post('/api/auth/register-owner', { fullName, email, phone, password });
        res.cookie(TOKEN_COOKIE, data.token, cookieOptions(SLIDING_COOKIE_MS));
        res.clearCookie(ADMIN_OWNER_COOKIE, clearCookieOptions());
        setFlash(res, 'success', `Welcome to PGMS Pro, ${data.user.fullName}!`);
        return res.redirect(getDashboardPathForRole(data.user.role));
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to register PG Owner account.'));
        return res.redirect('/login');
    }
});

router.post('/forgot-password', noCacheProtectedRoutes, loginLimiter, async (req, res) => {
    const email = String(req.body.email || '').trim();
    const phone = String(req.body.phone || '').trim();
    const newPassword = String(req.body.newPassword || '');

    if (!email || !phone || newPassword.trim().length < 6) {
        setFlash(res, 'danger', 'Registered email, mobile number, and new password (min 6 chars) are required.');
        return res.redirect('/login');
    }

    try {
        const api = createApiClient();
        const { data } = await api.post('/api/auth/forgot-password', { email, phone, newPassword });
        setFlash(res, 'success', data.message || 'Password reset successfully. Please sign in.');
        return res.redirect('/login');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to reset password.'));
        return res.redirect('/login');
    }
});

router.post('/change-password', requireAuth, async (req, res) => {
    const returnTo = String(req.body.returnTo || '').trim() || getDashboardPathForRole(req.user.role);
    const currentPassword = String(req.body.currentPassword || '');
    const newPassword = String(req.body.newPassword || '');
    const confirmPassword = String(req.body.confirmPassword || '');

    if (!currentPassword || !newPassword) {
        setFlash(res, 'danger', 'Current password and new password are required.');
        return res.redirect(returnTo);
    }
    if (newPassword.trim().length < 6) {
        setFlash(res, 'danger', 'New password must be at least 6 characters.');
        return res.redirect(returnTo);
    }
    if (confirmPassword && newPassword !== confirmPassword) {
        setFlash(res, 'danger', 'New password and confirmation do not match.');
        return res.redirect(returnTo);
    }

    try {
        const api = createApiClient(req.authToken);
        await api.post('/api/auth/change-password', {
            currentPassword,
            newPassword: newPassword.trim()
        });
        setFlash(res, 'success', 'Password updated successfully.');
        return res.redirect(returnTo);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Unable to update password.'));
        return res.redirect(returnTo);
    }
});

module.exports = router;
