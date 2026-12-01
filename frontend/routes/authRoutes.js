const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const {
    TOKEN_COOKIE,
    ADMIN_OWNER_COOKIE,
    cookieOptions,
    clearCookieOptions,
    getDashboardPathForRole
} = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');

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

module.exports = router;
