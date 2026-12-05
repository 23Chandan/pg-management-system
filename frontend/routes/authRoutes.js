const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const {
    TOKEN_COOKIE,
    ADMIN_OWNER_COOKIE,
    cookieOptions,
    clearCookieOptions,
    getDashboardPathForRole
} = require('../middleware/authMiddleware');
const { setFlash, setPaidReceipt } = require('../middleware/flash');

const router = express.Router();

router.get('/', (req, res) => {
    if (req.user) {
        return res.redirect(getDashboardPathForRole(req.user.role));
    }
    return res.redirect('/login');
});

router.get('/login', (req, res) => {
    if (req.user) {
        return res.redirect(getDashboardPathForRole(req.user.role));
    }
    return res.render('auth/login', { title: 'Sign In' });
});

router.post('/login', async (req, res) => {
    const { email, password } = req.body;

    if (!email || !password) {
        setFlash(res, 'danger', 'Email and password are required.');
        return res.redirect('/login');
    }

    try {
        const api = createApiClient();
        const { data } = await api.post('/api/auth/login', { email, password });

        res.cookie(TOKEN_COOKIE, data.token, cookieOptions());
        res.clearCookie(ADMIN_OWNER_COOKIE, clearCookieOptions());

        setFlash(res, 'success', `Welcome back, ${data.user.fullName}!`);
        return res.redirect(getDashboardPathForRole(data.user.role));
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Invalid email or password.'));
        return res.redirect('/login');
    }
});

router.post('/logout', (req, res) => {
    res.clearCookie(TOKEN_COOKIE, clearCookieOptions());
    res.clearCookie(ADMIN_OWNER_COOKIE, clearCookieOptions());
    setFlash(res, 'info', 'You have been signed out.');
    return res.redirect('/login');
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

module.exports = router;
