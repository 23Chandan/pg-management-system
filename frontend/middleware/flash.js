const { cookieOptions, clearCookieOptions } = require('./cookieConfig');

const FLASH_COOKIE = 'pgms_flash';
const PAYMENT_CONFIRM_COOKIE = 'pgms_payment_confirm';
const PAID_RECEIPT_COOKIE = 'pgms_paid_receipt';
const WHATSAPP_SHARE_COOKIE = 'pgms_wa_share';
const WHATSAPP_WARNING_COOKIE = 'pgms_wa_warning';
const ONBOARDING_SUMMARY_COOKIE = 'pgms_onb_summary';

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

function setWhatsAppShareBanner(res, payload) {
    if (!payload || !payload.whatsappShareUrl) return;
    res.cookie(WHATSAPP_SHARE_COOKIE, JSON.stringify(payload), cookieOptions(5 * 60 * 1000));
}

function setWhatsAppWarning(res, message) {
    if (!message) return;
    res.cookie(WHATSAPP_WARNING_COOKIE, JSON.stringify({ message: String(message) }), cookieOptions(60 * 1000));
}

function setOnboardingSummary(res, payload) {
    if (!payload) return;
    res.cookie(ONBOARDING_SUMMARY_COOKIE, JSON.stringify(payload), cookieOptions(5 * 60 * 1000));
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

    res.locals.whatsAppShareBanner = null;
    const rawWaShare = req.cookies?.[WHATSAPP_SHARE_COOKIE];
    if (rawWaShare) {
        try {
            res.locals.whatsAppShareBanner = JSON.parse(rawWaShare);
        } catch {
            res.locals.whatsAppShareBanner = null;
        }
        res.clearCookie(WHATSAPP_SHARE_COOKIE, clearCookieOptions());
    }

    res.locals.whatsAppWarning = null;
    const rawWaWarn = req.cookies?.[WHATSAPP_WARNING_COOKIE];
    if (rawWaWarn) {
        try {
            res.locals.whatsAppWarning = JSON.parse(rawWaWarn);
        } catch {
            res.locals.whatsAppWarning = null;
        }
        res.clearCookie(WHATSAPP_WARNING_COOKIE, clearCookieOptions());
    }

    res.locals.onboardingSummary = null;
    const rawOnbSummary = req.cookies?.[ONBOARDING_SUMMARY_COOKIE];
    if (rawOnbSummary) {
        try {
            res.locals.onboardingSummary = JSON.parse(rawOnbSummary);
        } catch {
            res.locals.onboardingSummary = null;
        }
        res.clearCookie(ONBOARDING_SUMMARY_COOKIE, clearCookieOptions());
    }

    res.locals.currentPath = req.path;
    next();
}

module.exports = {
    setFlash,
    setPaymentConfirmation,
    setPaidReceipt,
    setWhatsAppShareBanner,
    setWhatsAppWarning,
    setOnboardingSummary,
    flashMiddleware
};
