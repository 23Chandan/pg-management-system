const { cookieOptions, clearCookieOptions } = require('./cookieConfig');

const FLASH_COOKIE = 'pgms_flash';

function setFlash(res, type, message) {
    res.cookie(FLASH_COOKIE, JSON.stringify({ type, message }), cookieOptions(60 * 1000));
}

function flashMiddleware(req, res, next) {
    res.locals.flash = null;
    const raw = req.cookies?.[FLASH_COOKIE];
    if (raw) {
        try {
            res.locals.flash = JSON.parse(raw);
        } catch {
            res.locals.flash = null;
        }
        res.clearCookie(FLASH_COOKIE, clearCookieOptions());
    }
    res.locals.currentPath = req.path;
    next();
}

module.exports = {
    setFlash,
    flashMiddleware
};
