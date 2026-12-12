const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { setFlash } = require('../middleware/flash');
const { buildWhatsAppLink } = require('../services/whatsappHelper');

const router = express.Router();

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
    const guestEmail = req.query.email ? String(req.query.email) : '';
    const bedLabel = req.query.bed ? String(req.query.bed) : '';

    try {
        const api = createApiClient();
        const { data } = await api.get(`/api/public/pgs/${encodeURIComponent(propertyCode)}`);

        return res.render('public/join-pg', {
            title: `Join ${data.name} — QR Self-Onboarding`,
            pg: data,
            submitted,
            submittedInfo: submitted ? { email: guestEmail, bedLabel } : null,
            errorMessage: null
        });
    } catch (err) {
        return res.status(err.response?.status || 404).render('public/join-pg', {
            title: 'PG Onboarding Not Found',
            pg: null,
            submitted: false,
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

        setFlash(res, 'success', data.message || 'Onboarding request submitted! Pending PG verification.');
        const bedParam = data.selectedBedLabel ? `&bed=${encodeURIComponent(data.selectedBedLabel)}` : '';
        return res.redirect(`/join/${encodeURIComponent(propertyCode)}?submitted=true&email=${encodeURIComponent(req.body.email || '')}${bedParam}`);
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to submit onboarding form.'));
        return res.redirect(`/join/${encodeURIComponent(propertyCode)}`);
    }
});

// Two-Mode Guest Self-Onboarding by Token
router.get('/onboard/:token', async (req, res) => {
    const token = String(req.params.token || '').trim();
    const submitted = req.query.submitted === 'true' || req.query.completed === 'true';
    const paymentReturned = req.query.payment === 'returned';
    const payUrl = req.query.payUrl ? String(req.query.payUrl) : '';
    const invoiceId = req.query.invoiceId ? String(req.query.invoiceId) : '';
    const frontendBaseUrl = `${req.protocol}://${req.get('host')}`;
    const api = createApiClient();

    try {
        const { data } = await api.get(`/api/public/onboard/${encodeURIComponent(token)}`, {
            params: { frontendBaseUrl }
        });
        const resolvedInvoiceId = invoiceId || data.initialInvoiceId || '';
        const directPayUrl = resolvedInvoiceId
            ? `${frontendBaseUrl}/pay/${resolvedInvoiceId}`
            : (data.directPayPageUrl || payUrl || '');

        return res.render('public/onboard-guest', {
            title: `Guest Self-Onboarding · ${data.propertyName}`,
            token,
            invite: data,
            submitted,
            paymentReturned,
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
            payUrl: '',
            directPayUrl: '',
            invoiceId: '',
            errorMessage: extractApiError(err, 'This onboarding link is invalid or has expired.')
        });
    }
});

router.post('/onboard/:token/otp/request', async (req, res) => {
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

router.post('/onboard/:token/otp/verify', async (req, res) => {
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

router.post('/onboard/:token', async (req, res) => {
    const token = String(req.params.token || '').trim();
    const frontendBaseUrl = `${req.protocol}://${req.get('host')}`;
    const api = createApiClient();
    const idProofBase64 = String(req.body.idProofBase64 || '').trim();

    try {
        if (!idProofBase64) {
            setFlash(res, 'danger', 'Please upload a photo or PDF of your ID document.');
            return res.redirect(`/onboard/${encodeURIComponent(token)}`);
        }

        const { data } = await api.post(`/api/public/onboard/${encodeURIComponent(token)}`, {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            dateOfBirth: req.body.dateOfBirth,
            gender: req.body.gender,
            permanentAddress: req.body.permanentAddress,
            occupationOrCollege: req.body.occupationOrCollege,
            emergencyContactName: req.body.emergencyContactName,
            emergencyContactPhone: req.body.emergencyContactPhone,
            idProofType: req.body.idProofType,
            idProofLast4: req.body.idProofLast4,
            idProofBase64,
            acceptedHouseRules: req.body.acceptedHouseRules === 'true' || req.body.acceptedHouseRules === 'on',
            frontendBaseUrl
        });

        const checkoutUrl = data.checkoutPaymentUrl || data.directPayPageUrl || `${frontendBaseUrl}/pay/${data.invoiceId}`;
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

// Direct Public Checkout Page for Initial Onboarding / Rent Invoice
router.get('/pay/:invoiceId', async (req, res) => {
    const invoiceId = Number(req.params.invoiceId);
    const linkId = String(req.query.link_id || req.query.linkId || '').trim();
    const api = createApiClient();

    try {
        if (linkId) {
            try {
                const { data: verifyRes } = await api.post(`/api/public/pay/${invoiceId}/verify-cashfree`, { orderId: linkId });
                if (verifyRes.status === 'paid' || verifyRes.status === 'already_processed') {
                    setFlash(res, 'success', `Payment confirmed (${verifyRes.paymentId || linkId})! Invoice is now ${verifyRes.invoiceStatus}.`);
                } else {
                    setFlash(res, 'warning', `Cashfree payment status: ${verifyRes.orderStatus || 'PENDING'}.`);
                }
            } catch (vErr) {
                setFlash(res, 'warning', extractApiError(vErr, 'Could not verify Cashfree payment status yet.'));
            }
        }

        const { data } = await api.get(`/api/public/pay/${invoiceId}`);
        return res.render('public/pay-invoice', {
            title: `Pay Invoice #${invoiceId} · ${data.propertyName}`,
            invoice: data,
            errorMessage: null
        });
    } catch (err) {
        return res.status(err.response?.status || 404).render('public/pay-invoice', {
            title: 'Invoice Not Found',
            invoice: null,
            errorMessage: extractApiError(err, 'Invoice could not be loaded.')
        });
    }
});

router.post('/pay/:invoiceId/cashfree-link', async (req, res) => {
    const invoiceId = Number(req.params.invoiceId);
    const frontendBaseUrl = `${req.protocol}://${req.get('host')}`;
    const api = createApiClient();

    try {
        const { data } = await api.post(`/api/public/pay/${invoiceId}/cashfree-link`, null, {
            params: { frontendBaseUrl }
        });
        if (data.linkUrl) {
            return res.redirect(data.linkUrl);
        }
        setFlash(res, 'warning', 'Payment link was created without a redirect URL.');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to generate Cashfree payment link.'));
    }

    return res.redirect(`/pay/${invoiceId}`);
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
