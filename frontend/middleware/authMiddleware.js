const { createApiClient } = require('../services/apiClient');
const { setFlash } = require('./flash');

const TOKEN_COOKIE = 'pgms_token';
const ADMIN_OWNER_COOKIE = 'pgms_admin_owner_id';

function cookieOptions(maxAgeMs = 8 * 60 * 60 * 1000) {
    return {
        httpOnly: true,
        sameSite: 'lax',
        secure: process.env.COOKIE_SECURE === 'true',
        maxAge: maxAgeMs
    };
}

function getDashboardPathForRole(role) {
    switch (role) {
        case 'SuperAdmin':
            return '/admin';
        case 'PgOwner':
            return '/owner';
        case 'PgManager':
            return '/manager';
        case 'Guest':
            return '/guest';
        default:
            return '/login';
    }
}

async function attachUserIfPresent(req, res, next) {
    res.locals.user = null;
    res.locals.selectedOwnerId = null;

    const token = req.cookies?.[TOKEN_COOKIE];
    if (!token) {
        return next();
    }

    const adminOwnerIdRaw = req.cookies?.[ADMIN_OWNER_COOKIE];
    const selectedOwnerId = adminOwnerIdRaw && /^\d+$/.test(adminOwnerIdRaw)
        ? parseInt(adminOwnerIdRaw, 10)
        : null;

    try {
        const api = createApiClient(token, selectedOwnerId);
        const { data: me } = await api.get('/api/auth/me');
        req.user = me;
        req.authToken = token;
        req.selectedOwnerId = me.role === 'SuperAdmin' ? selectedOwnerId : me.ownerId;

        res.locals.user = me;
        res.locals.selectedOwnerId = req.selectedOwnerId;
    } catch (err) {
        if (err.response?.status === 401) {
            res.clearCookie(TOKEN_COOKIE);
            res.clearCookie(ADMIN_OWNER_COOKIE);
        }
    }

    return next();
}

function requireAuth(req, res, next) {
    if (!req.user || !req.authToken) {
        if (req.headers.accept?.includes('application/json') || req.xhr) {
            return res.status(401).json({ message: 'Authentication required.' });
        }
        setFlash(res, 'warning', 'Please sign in to continue.');
        return res.redirect('/login');
    }
    return next();
}

function requireRole(...allowedRoles) {
    return (req, res, next) => {
        if (!req.user) {
            return res.redirect('/login');
        }
        if (!allowedRoles.includes(req.user.role)) {
            if (req.headers.accept?.includes('application/json') || req.xhr) {
                return res.status(403).json({ message: 'Forbidden for your role.' });
            }
            setFlash(res, 'danger', 'You do not have permission to access that section.');
            return res.redirect(getDashboardPathForRole(req.user.role));
        }
        return next();
    };
}

module.exports = {
    TOKEN_COOKIE,
    ADMIN_OWNER_COOKIE,
    cookieOptions,
    getDashboardPathForRole,
    attachUserIfPresent,
    requireAuth,
    requireRole
};
