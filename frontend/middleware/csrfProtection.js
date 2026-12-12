const { getAllowedAppOrigin } = require('../services/appUrl');

const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS']);

function csrfOriginCheck(req, res, next) {
    if (SAFE_METHODS.has(req.method)) {
        return next();
    }

    const secFetchSite = String(req.get('Sec-Fetch-Site') || '').trim().toLowerCase();
    if (secFetchSite === 'cross-site') {
        return rejectCsrf(req, res, 'Cross-site state-changing requests are forbidden.');
    }

    let expectedOrigin;
    try {
        expectedOrigin = getAllowedAppOrigin(req);
    } catch (err) {
        console.error('CSRF origin configuration error:', err.message);
        return rejectCsrf(req, res, 'Server origin configuration is invalid.');
    }

    const originHeader = req.get('Origin');
    if (originHeader) {
        try {
            const actualOrigin = new URL(originHeader).origin;
            if (actualOrigin !== expectedOrigin) {
                return rejectCsrf(req, res, 'Origin mismatch on state-changing request.');
            }
            return next();
        } catch {
            return rejectCsrf(req, res, 'Invalid Origin header.');
        }
    }

    const refererHeader = req.get('Referer');
    if (refererHeader) {
        try {
            const refererOrigin = new URL(refererHeader).origin;
            if (refererOrigin !== expectedOrigin) {
                return rejectCsrf(req, res, 'Referer origin mismatch on state-changing request.');
            }
            return next();
        } catch {
            return rejectCsrf(req, res, 'Invalid Referer header.');
        }
    }

    if (secFetchSite === 'same-origin' || secFetchSite === 'none') {
        return next();
    }

    if (process.env.NODE_ENV === 'production') {
        return rejectCsrf(req, res, 'Missing Origin/Referer header on state-changing request.');
    }

    return next();
}

function rejectCsrf(req, res, reason) {
    if (req.headers.accept?.includes('application/json') || req.xhr) {
        return res.status(403).json({ message: 'Forbidden: CSRF/Origin verification failed.' });
    }
    return res.status(403).render('error', {
        title: 'Forbidden',
        statusCode: 403,
        message: process.env.NODE_ENV === 'production'
            ? 'Your request could not be verified. Please refresh the page and try again.'
            : reason
    });
}

module.exports = { csrfOriginCheck };
