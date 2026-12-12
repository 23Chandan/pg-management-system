const { rateLimit } = require('express-rate-limit');
const { setFlash } = require('./flash');

function createAuthOtpLimiter({ max = 5, windowMs = 60 * 1000, redirectTo } = {}) {
    return rateLimit({
        windowMs,
        limit: max,
        standardHeaders: 'draft-7',
        legacyHeaders: false,
        handler(req, res) {
            const message = 'Too many attempts. Please wait a minute before trying again.';
            if (req.headers.accept?.includes('application/json') || req.xhr || !redirectTo) {
                return res.status(429).json({ success: false, message });
            }

            setFlash(res, 'danger', message);
            const target = typeof redirectTo === 'function' ? redirectTo(req) : redirectTo;
            return res.status(429).redirect(target);
        }
    });
}

module.exports = { createAuthOtpLimiter };
