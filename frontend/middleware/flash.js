const { cookieOptions, clearCookieOptions } = require('./cookieConfig');

const FLASH_COOKIE = 'pgms_flash';
const PAYMENT_CONFIRM_COOKIE = 'pgms_payment_confirm';
const PAID_RECEIPT_COOKIE = 'pgms_paid_receipt';

function setFlash(res, type, message) {
    res.cookie(FLASH_COOKIE, JSON.stringify({ type, message }), cookieOptions(60 * 1000));
}

function setPaymentConfirmation(res, payment) {
    if (!payment) return;
    res.cookie(PAYMENT_CONFIRM_COOKIE, JSON.stringify(payment), cookieOptions(5 * 60 * 1000));
}

function setPaidReceipt(res, payment) {
    if (!payment) return;
    res.cookie(PAID_RECEIPT_COOKIE, JSON.stringify(payment), cookieOptions(5 * 60 * 1000));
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

    res.locals.paymentConfirmation = null;
    const rawConfirm = req.cookies?.[PAYMENT_CONFIRM_COOKIE];
    if (rawConfirm) {
        try {
            res.locals.paymentConfirmation = JSON.parse(rawConfirm);
        } catch {
            res.locals.paymentConfirmation = null;
        }
        res.clearCookie(PAYMENT_CONFIRM_COOKIE, clearCookieOptions());
    }

    res.locals.paidReceipt = null;
    const rawReceipt = req.cookies?.[PAID_RECEIPT_COOKIE];
    if (rawReceipt) {
        try {
            res.locals.paidReceipt = JSON.parse(rawReceipt);
        } catch {
            res.locals.paidReceipt = null;
        }
        res.clearCookie(PAID_RECEIPT_COOKIE, clearCookieOptions());
    }

    res.locals.currentPath = req.path;
    next();
}

module.exports = {
    setFlash,
    setPaymentConfirmation,
    setPaidReceipt,
    flashMiddleware
};
