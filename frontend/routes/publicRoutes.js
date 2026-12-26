const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { setFlash } = require('../middleware/flash');
const { cookieOptions, clearCookieOptions } = require('../middleware/cookieConfig');
const { buildWhatsAppLink } = require('../services/whatsappHelper');
const { resolveFrontendBaseUrl } = require('../services/appUrl');
const { getDashboardPathForRole } = require('../middleware/authMiddleware');
const { createAuthOtpLimiter } = require('../middleware/rateLimiters');

const JOIN_OTP_COOKIE = 'pgms_join_otp';

const router = express.Router();
const joinOtpLimiter = createAuthOtpLimiter({
    max: 5,
    windowMs: 60 * 1000,
    redirectTo: (req) => `/join/${encodeURIComponent(String(req.params.propertyCode || '').trim())}?submitted=true`
});
const onboardOtpLimiter = createAuthOtpLimiter({ max: 5, windowMs: 60 * 1000 });

router.get('/invoices/:id/pdf', async (req, res) => {
    const invoiceId = Number(req.params.id);
    if (!Number.isInteger(invoiceId) || invoiceId <= 0) {
        return res.status(404).send('Invoice not found.');
    }
    const token = String(req.query.token || '').trim();
    const authToken = req.cookies?.pgms_token || req.authToken || '';
    try {
        const api = createApiClient(authToken || undefined);
        const response = await api.get(`/api/invoices/${invoiceId}/pdf`, {
            params: token ? { token } : {},
            responseType: 'arraybuffer'
        });
        res.set('Content-Type', 'application/pdf');
        if (response.headers['content-disposition']) {
            res.set('Content-Disposition', response.headers['content-disposition']);
        } else {
            res.set('Content-Disposition', `inline; filename="Receipt-INV-${invoiceId}.pdf"`);
        }
        return res.send(Buffer.from(response.data));
    } catch (err) {
        return res.status(err.response?.status || 404).send(extractApiError(err, 'Unable to load payment receipt PDF.'));
    }
});

router.get('/property-images/:imageId', async (req, res) => {
    const imageId = Number(req.params.imageId);
    if (!Number.isInteger(imageId) || imageId <= 0) {
        return res.status(404).end();
    }
    try {
        const api = createApiClient();
        const headers = {};
        if (req.headers['if-none-match']) {
            headers['If-None-Match'] = req.headers['if-none-match'];
        }
        const response = await api.get(`/api/public/property-images/${imageId}`, {
            headers,
            responseType: 'arraybuffer',
            validateStatus: (s) => (s >= 200 && s < 300) || s === 304
        });
        if (response.headers['etag']) {
            res.set('ETag', response.headers['etag']);
        }
        res.set('Cache-Control', response.headers['cache-control'] || 'public, max-age=604800, immutable');
        if (response.status === 304) {
            return res.status(304).end();
        }
        res.set('Content-Type', response.headers['content-type'] || 'image/jpeg');
        return res.send(Buffer.from(response.data));
    } catch {
        return res.status(404).end();
    }
});

router.get('/find-pg', async (req, res) => {
    const city = String(req.query.city || '').trim();
    const sharing = String(req.query.sharing || '').trim();
    const availableOnly = req.query.availableOnly === 'true';

    try {
        const api = createApiClient();
        const { data } = await api.get('/api/public/pgs', {
            params: {
                ...(city ? { city } : {}),
                ...(sharing ? { sharing } : {}),
                ...(availableOnly ? { availableOnly: true } : {})
            }
        });

        return res.render('public/find-pg', {
            title: 'Find a PG — PGMS Directory',
            listings: data || [],
            filters: { city, sharing, availableOnly }
        });
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to load PG directory right now.'));
        return res.render('public/find-pg', {
            title: 'Find a PG — PGMS Directory',
            listings: [],
            filters: { city, sharing, availableOnly }
        });
    }
});

router.get('/join/:propertyCode', async (req, res) => {
    const propertyCode = String(req.params.propertyCode || '').trim();
    const submitted = req.query.submitted === 'true';
    const verified = req.query.verified === 'true';
    const guestEmail = req.query.email ? String(req.query.email) : '';
    const bedLabel = req.query.bed ? String(req.query.bed) : '';

    let joinOtp = null;
    const rawJoinOtp = req.cookies?.[JOIN_OTP_COOKIE];
    if (rawJoinOtp) {
        try {
            joinOtp = JSON.parse(rawJoinOtp);
        } catch {
            joinOtp = null;
        }
    }
    if (verified && rawJoinOtp) {
        res.clearCookie(JOIN_OTP_COOKIE, clearCookieOptions());
        joinOtp = null;
    }

    try {
        const api = createApiClient();
        const { data } = await api.get(`/api/public/pgs/${encodeURIComponent(propertyCode)}`);

        return res.render('public/join-pg', {
            title: `Join ${data.name} — QR Self-Onboarding`,
            pg: data,
            submitted,
            verified,
            joinOtp,
            submittedInfo: submitted ? { email: guestEmail || joinOtp?.email || '', bedLabel: bedLabel || joinOtp?.bedLabel || '' } : null,
            errorMessage: null
        });
    } catch (err) {
        return res.status(err.response?.status || 404).render('public/join-pg', {
            title: 'PG Onboarding Not Found',
            pg: null,
            submitted: false,
            verified: false,
            joinOtp: null,
            submittedInfo: null,
            errorMessage: extractApiError(err, `PG property code "${propertyCode}" was not found.`)
        });
    }
});

router.post('/join/:propertyCode', async (req, res) => {
    const propertyCode = String(req.params.propertyCode || '').trim();
    const api = createApiClient();

    try {
        const { data } = await api.post(`/api/public/join/${encodeURIComponent(propertyCode)}`, {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: req.body.password || null,
            dateOfBirth: req.body.dateOfBirth || null,
            idProofNumber: req.body.idProofNumber || null,
            preferredBedId: req.body.preferredBedId ? Number(req.body.preferredBedId) : null,
            expectedCheckInDate: req.body.expectedCheckInDate || null,
            notes: req.body.notes || null
        });

        if (data.requiresOtpVerification) {
            res.cookie(JOIN_OTP_COOKIE, JSON.stringify({
                phone: req.body.phone,
                maskedPhone: data.maskedPhone,
                devOtpPreview: data.devOtpPreview || null,
                email: req.body.email || '',
                bedLabel: data.selectedBedLabel || ''
            }), cookieOptions(10 * 60 * 1000));
        } else {
            res.clearCookie(JOIN_OTP_COOKIE, clearCookieOptions());
        }

        setFlash(res, 'success', data.message || 'Onboarding request submitted! Pending PG verification.');
        const bedParam = data.selectedBedLabel ? `&bed=${encodeURIComponent(data.selectedBedLabel)}` : '';
        return res.redirect(`/join/${encodeURIComponent(propertyCode)}?submitted=true&email=${encodeURIComponent(req.body.email || '')}${bedParam}`);
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to submit onboarding form.'));
        return res.redirect(`/join/${encodeURIComponent(propertyCode)}`);
    }
});

router.post('/join/:propertyCode/verify-otp', joinOtpLimiter, async (req, res) => {
    const propertyCode = String(req.params.propertyCode || '').trim();
    let phone = String(req.body.phone || '').trim();
    if (!phone && req.cookies?.[JOIN_OTP_COOKIE]) {
        try {
            phone = JSON.parse(req.cookies[JOIN_OTP_COOKIE]).phone || '';
        } catch {
            phone = '';
        }
    }
    const otp = String(req.body.otp || '').trim();
    const api = createApiClient();

    try {
        const { data } = await api.post(`/api/public/join/${encodeURIComponent(propertyCode)}/verify-otp`, {
            phone,
            otp
        });
        res.clearCookie(JOIN_OTP_COOKIE, clearCookieOptions());
        setFlash(res, 'success', data.message || 'Mobile verified! Your guest account is now active.');
        return res.redirect(`/join/${encodeURIComponent(propertyCode)}?submitted=true&verified=true`);
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Invalid or expired OTP.'));
        return res.redirect(`/join/${encodeURIComponent(propertyCode)}?submitted=true`);
    }
});

router.post('/join/:propertyCode/resend-otp', joinOtpLimiter, async (req, res) => {
    const propertyCode = String(req.params.propertyCode || '').trim();
    let joinOtp = null;
    if (req.cookies?.[JOIN_OTP_COOKIE]) {
        try {
            joinOtp = JSON.parse(req.cookies[JOIN_OTP_COOKIE]);
        } catch {
            joinOtp = null;
        }
    }
    const phone = String(req.body.phone || joinOtp?.phone || '').trim();
    const api = createApiClient();

    try {
        const { data } = await api.post(`/api/public/join/${encodeURIComponent(propertyCode)}/resend-otp`, { phone });
        if (joinOtp) {
            res.cookie(JOIN_OTP_COOKIE, JSON.stringify({
                ...joinOtp,
                maskedPhone: data.maskedPhone || joinOtp.maskedPhone,
                devOtpPreview: data.devOtpPreview || null
            }), cookieOptions(10 * 60 * 1000));
        }
        setFlash(res, 'info', data.message || 'Verification OTP resent.');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to resend verification OTP.'));
    }

    return res.redirect(`/join/${encodeURIComponent(propertyCode)}?submitted=true`);
});

// Two-Mode Guest Self-Onboarding by Token (/onboard/:token and /register/:token)
router.get(['/onboard/:token/status', '/register/:token/status'], async (req, res) => {
    const token = String(req.params.token || '').trim();
    const orderId = String(req.query.order_id || req.query.orderId || req.query.link_id || req.query.linkId || '').trim();
    const api = createApiClient();
    try {
        const { data } = await api.get(`/api/public/onboard/${encodeURIComponent(token)}/status`, {
            params: orderId ? { order_id: orderId } : {}
        });
        return res.json(data);
    } catch (err) {
        const status = err.response?.status || 500;
        return res.status(status).json({
            status: 'PENDING',
            gatewayStatus: 'ERROR',
            message: 'Unable to verify payment status with Cashfree right now.',
            error: extractApiError(err, 'Verification request failed.')
        });
    }
});

router.get(['/onboard/:token', '/register/:token'], async (req, res) => {
    const token = String(req.params.token || '').trim();
    const submitted = req.query.submitted === 'true' || req.query.completed === 'true';
    const paymentReturned = req.query.payment === 'returned';
    const orderId = String(req.query.order_id || req.query.orderId || req.query.link_id || req.query.linkId || '').trim();
    const payUrl = req.query.payUrl ? String(req.query.payUrl) : '';
    const invoiceId = req.query.invoiceId ? String(req.query.invoiceId) : '';
    const frontendBaseUrl = resolveFrontendBaseUrl(req);
    const api = createApiClient();

    let initialVerification = null;
    try {
        // Because webhooks cannot reach localhost, actively verify with Cashfree on return
        if (paymentReturned) {
            try {
                const { data: verifyData } = await api.post(
                    `/api/public/onboard/${encodeURIComponent(token)}/verify-payment`,
                    null,
                    { params: orderId ? { order_id: orderId } : {} }
                );
                initialVerification = verifyData;
            } catch (vErr) {
                initialVerification = {
                    status: 'PENDING',
                    gatewayStatus: 'ERROR',
                    message: 'Unable to verify payment status with Cashfree right now.',
                    error: extractApiError(vErr, 'Cashfree verification call failed.')
                };
            }
        }

        const { data } = await api.get(`/api/public/onboard/${encodeURIComponent(token)}`, {
            params: { frontendBaseUrl }
        });
        const resolvedInvoiceId = invoiceId || data.initialInvoiceId || '';
        const directPayUrl = data.directPayPageUrl || payUrl || '';

        return res.render('public/onboard-guest', {
            title: `Guest Self-Onboarding · ${data.propertyName}`,
            token,
            invite: data,
            submitted,
            paymentReturned,
            orderId: orderId || data.gatewayOrderId || '',
            initialVerification,
            payUrl: data.checkoutPaymentUrl || payUrl || directPayUrl,
            directPayUrl,
            invoiceId: resolvedInvoiceId,
            errorMessage: null
        });
    } catch (err) {
        return res.status(err.response?.status || 404).render('public/onboard-guest', {
            title: 'Onboarding Link Invalid',
            token,
            invite: null,
            submitted: false,
            paymentReturned: false,
            orderId: '',
            initialVerification: null,
            payUrl: '',
            directPayUrl: '',
            invoiceId: '',
            errorMessage: extractApiError(err, 'This onboarding link is invalid or has expired.')
        });
    }
});

router.post(['/onboard/:token/otp/request', '/register/:token/otp/request'], onboardOtpLimiter, async (req, res) => {
    const token = String(req.params.token || '').trim();
    const api = createApiClient();
    try {
        const { data } = await api.post(`/api/public/onboard/${encodeURIComponent(token)}/otp/request`);
        return res.json(data);
    } catch (err) {
        const status = err.response?.status || 400;
        return res.status(status).json({
            success: false,
            message: extractApiError(err, 'Unable to send verification OTP.')
        });
    }
});

router.post(['/onboard/:token/otp/verify', '/register/:token/otp/verify'], onboardOtpLimiter, async (req, res) => {
    const token = String(req.params.token || '').trim();
    const api = createApiClient();
    try {
        const { data } = await api.post(`/api/public/onboard/${encodeURIComponent(token)}/otp/verify`, {
            otp: String(req.body.otp || '').trim()
        });
        return res.json(data);
    } catch (err) {
        const status = err.response?.status || 400;
        return res.status(status).json({
            success: false,
            message: extractApiError(err, 'Invalid or expired OTP.')
        });
    }
});

router.post(['/onboard/:token', '/register/:token'], async (req, res) => {
    const token = String(req.params.token || '').trim();
    const frontendBaseUrl = resolveFrontendBaseUrl(req);
    const api = createApiClient();
    const idProofBase64 = String(req.body.idProofBase64 || '').trim();
    const aadhaarFrontBase64 = String(req.body.aadhaarFrontBase64 || '').trim();
    const aadhaarBackBase64 = String(req.body.aadhaarBackBase64 || '').trim();

    try {
        if (!idProofBase64 && (!aadhaarFrontBase64 || !aadhaarBackBase64)) {
            setFlash(res, 'danger', 'Please upload both Aadhaar Card Front and Back images.');
            return res.redirect(`/onboard/${encodeURIComponent(token)}`);
        }

        const { data } = await api.post(`/api/public/onboard/${encodeURIComponent(token)}`, {
            fullName: req.body.fullName,
            email: req.body.email || null,
            phone: req.body.phone,
            dateOfBirth: req.body.dateOfBirth || null,
            gender: req.body.gender || null,
            permanentAddress: req.body.permanentAddress || null,
            occupationOrCollege: req.body.occupationOrCollege || null,
            emergencyContactName: req.body.emergencyContactName,
            emergencyContactPhone: req.body.emergencyContactPhone,
            idProofType: req.body.idProofType || 'Aadhaar',
            idProofLast4: req.body.idProofLast4 || null,
            idProofBase64: idProofBase64 || null,
            aadhaarFrontBase64: aadhaarFrontBase64 || null,
            aadhaarBackBase64: aadhaarBackBase64 || null,
            acceptedHouseRules: req.body.acceptedHouseRules === 'true' || req.body.acceptedHouseRules === 'on',
            frontendBaseUrl,
            paymentMode: req.body.paymentMode || 'Online'
        });

        if (String(data.paymentMode || '').toLowerCase() === 'cash') {
            setFlash(res, 'success', data.message || 'Registration submitted! Please pay cash at the PG desk.');
            return res.redirect(`/onboard/${encodeURIComponent(token)}?submitted=true&invoiceId=${data.invoiceId}`);
        }

        const checkoutUrl = data.checkoutPaymentUrl || data.directPayPageUrl || '';
        if (checkoutUrl && /^https?:\/\//i.test(checkoutUrl) && !checkoutUrl.includes('/pay/')) {
            return res.redirect(checkoutUrl);
        }

        setFlash(res, 'success', data.message || 'Details saved! Complete payment below to activate your stay.');
        const payParam = encodeURIComponent(checkoutUrl);
        return res.redirect(`/onboard/${encodeURIComponent(token)}?submitted=true&invoiceId=${data.invoiceId}&payUrl=${payParam}`);
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to submit self-onboarding details.'));
        return res.redirect(`/onboard/${encodeURIComponent(token)}`);
    }
});

// Fallback if WhatsApp button omits trailing slash before numeric invoiceId (/pay123 -> /pay/123)
router.get(/^\/pay(\d+)$/, (req, res) => {
    return res.redirect(302, `/pay/${encodeURIComponent(req.params[0])}`);
});

// Direct Public Checkout Page for Initial Onboarding / Rent Invoice (signed token)
router.get('/pay/:token', async (req, res) => {
    const token = String(req.params.token || '').trim();
    const linkId = String(req.query.link_id || req.query.linkId || '').trim();
    const api = createApiClient();

    try {
        if (linkId) {
            try {
                const { data: verifyRes } = await api.post(`/api/public/pay/${encodeURIComponent(token)}/verify-cashfree`, { orderId: linkId });
                if (verifyRes.status === 'paid' || verifyRes.status === 'already_processed') {
                    setFlash(res, 'success', `Payment confirmed (${verifyRes.paymentId || linkId})! Invoice is now ${verifyRes.invoiceStatus}.`);
                } else {
                    setFlash(res, 'warning', `Cashfree payment status: ${verifyRes.orderStatus || 'PENDING'}.`);
                }
            } catch (vErr) {
                setFlash(res, 'warning', extractApiError(vErr, 'Could not verify Cashfree payment status yet.'));
            }
        }

        const { data } = await api.get(`/api/public/pay/${encodeURIComponent(token)}`);
        return res.render('public/pay-invoice', {
            title: `Pay Invoice #${data.invoiceId} · ${data.propertyName}`,
            payToken: token,
            invoice: data,
            errorMessage: null
        });
    } catch (err) {
        return res.status(err.response?.status || 404).render('public/pay-invoice', {
            title: 'Invoice Not Found',
            payToken: token,
            invoice: null,
            errorMessage: extractApiError(err, 'Invoice could not be loaded.')
        });
    }
});

router.post('/pay/:token/cashfree-link', async (req, res) => {
    const token = String(req.params.token || '').trim();
    const frontendBaseUrl = resolveFrontendBaseUrl(req);
    const api = createApiClient();

    try {
        const { data } = await api.post(`/api/public/pay/${encodeURIComponent(token)}/cashfree-link`, null, {
            params: { frontendBaseUrl }
        });
        if (data.linkUrl) {
            return res.redirect(data.linkUrl);
        }
        setFlash(res, 'warning', 'Payment link was created without a redirect URL.');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to generate Cashfree payment link.'));
    }

    return res.redirect(`/pay/${encodeURIComponent(token)}`);
});

router.post('/pay/:token/cashfree-order', async (req, res) => {
    const token = String(req.params.token || '').trim();
    const frontendBaseUrl = resolveFrontendBaseUrl(req);
    const api = createApiClient();

    try {
        const { data } = await api.post(`/api/public/pay/${encodeURIComponent(token)}/cashfree-order`, null, {
            params: { frontendBaseUrl }
        });
        return res.json(data);
    } catch (err) {
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Unable to initiate Cashfree Sandbox Checkout.')
        });
    }
});

router.get('/payment-status', async (req, res) => {
    const orderId = String(req.query.order_id || req.query.orderId || '').trim();
    const invoiceId = String(req.query.invoice_id || req.query.invoiceId || '').trim();

    if (!orderId) {
        return res.status(400).render('payment-status', {
            title: 'Payment Status',
            verification: null,
            error: 'Missing Cashfree order_id in return URL.',
            guestDetailsUrl: null,
            retryPayUrl: invoiceId ? `/pay/${encodeURIComponent(invoiceId)}` : null
        });
    }

    try {
        const api = createApiClient();
        const { data } = await api.get(`/api/payments/cashfree/verify/${encodeURIComponent(orderId)}`, {
            params: invoiceId ? { invoiceId } : {}
        });

        let guestDetailsUrl = null;
        if (req.user) {
            if (req.user.role === 'Guest') {
                guestDetailsUrl = '/guest?tab=payments';
            } else if (data.guestUserId) {
                const basePath = getDashboardPathForRole(req.user.role);
                guestDetailsUrl = `${basePath}/guests/${data.guestUserId}`;
            } else {
                guestDetailsUrl = getDashboardPathForRole(req.user.role);
            }
        }

        return res.render('payment-status', {
            title: data.status === 'paid' || data.status === 'already_processed'
                ? 'Payment Successful'
                : 'Payment Status',
            verification: data,
            error: null,
            guestDetailsUrl,
            retryPayUrl: data.invoiceId ? `/pay/${data.invoiceId}` : (invoiceId ? `/pay/${encodeURIComponent(invoiceId)}` : null)
        });
    } catch (err) {
        return res.status(err.response?.status || 400).render('payment-status', {
            title: 'Payment Verification Issue',
            verification: null,
            error: extractApiError(err, 'Unable to verify Cashfree payment status.'),
            guestDetailsUrl: req.user ? getDashboardPathForRole(req.user.role) : null,
            retryPayUrl: invoiceId ? `/pay/${encodeURIComponent(invoiceId)}` : null
        });
    }
});

router.get('/privacy-policy', (req, res) => {
    return res.render('public/privacy-policy', {
        title: 'Privacy Policy'
    });
});

router.get(['/terms', '/terms-of-service'], (req, res) => {
    return res.render('public/terms', {
        title: 'Terms of Service'
    });
});

router.get('/cookie-policy', (req, res) => {
    return res.render('public/cookie-policy', {
        title: 'Cookie Policy'
    });
});

router.get('/contact', (req, res) => {
    return res.render('public/contact', {
        title: 'About & Contact',
        submitted: req.query.submitted === 'true',
        submittedData: req.query.submitted === 'true' ? {
            name: String(req.query.name || ''),
            email: String(req.query.email || ''),
            subject: String(req.query.subject || '')
        } : null,
        formData: {}
    });
});

router.post('/contact', (req, res) => {
    const name = String(req.body.name || '').trim();
    const email = String(req.body.email || '').trim();
    const subject = String(req.body.subject || '').trim();
    const message = String(req.body.message || '').trim();

    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    if (!name || !emailRegex.test(email) || !subject || message.length < 10) {
        setFlash(res, 'danger', 'Please complete all required fields with a valid email and a message of at least 10 characters.');
        return res.status(400).render('public/contact', {
            title: 'About & Contact',
            submitted: false,
            submittedData: null,
            formData: { name, email, subject, message }
        });
    }

    console.info('[Contact Inquiry]', {
        receivedAt: new Date().toISOString(),
        name,
        email,
        subject,
        messageLength: message.length
    });

    setFlash(res, 'success', 'Your message has been sent. Our support team will get back to you soon.');
    return res.redirect(
        `/contact?submitted=true&name=${encodeURIComponent(name)}&email=${encodeURIComponent(email)}&subject=${encodeURIComponent(subject)}`
    );
});

module.exports = router;
