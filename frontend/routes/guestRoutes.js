const crypto = require('crypto');
const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { requireAuth, requireRole } = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');

const router = express.Router();

router.use(requireAuth, requireRole('Guest'));

router.get('/', async (req, res) => {
    const api = createApiClient(req.authToken);

    try {
        const [staysRes, invoicesRes, onboardingPaymentsRes] = await Promise.all([
            api.get('/api/guests/my-stay'),
            api.get('/api/invoices'),
            api.get('/api/onboarding-payments/my')
        ]);

        const stays = staysRes.data || [];
        const invoices = invoicesRes.data || [];
        const onboardingPayments = onboardingPaymentsRes.data || [];
        const activeStay = stays.find(s => s.isActive) || stays[0] || null;
        const totalDue = invoices.reduce((sum, inv) => sum + Number(inv.balanceDue || 0), 0);
        const totalPaid = invoices.reduce((sum, inv) => sum + Number(inv.amountPaid || 0), 0);
        const payments = invoices
            .flatMap(inv => (inv.payments || []).map(p => ({ ...p, billingMonth: inv.billingMonth })))
            .sort((a, b) => new Date(b.paidAt) - new Date(a.paidAt));

        return res.render('guest/dashboard', {
            title: 'Guest Portal — Pay Rent Online',
            stays,
            activeStay,
            invoices,
            payments,
            onboardingPayments,
            totals: {
                totalDue,
                totalPaid,
                unpaidCount: invoices.filter(i => i.status !== 'Paid').length
            }
        });
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to load Guest Portal.'));
        return res.render('guest/dashboard', {
            title: 'Guest Portal — Pay Rent Online',
            stays: [],
            activeStay: null,
            invoices: [],
            payments: [],
            onboardingPayments: [],
            totals: { totalDue: 0, totalPaid: 0, unpaidCount: 0 }
        });
    }
});

router.post('/invoices/:id/razorpay-order', async (req, res) => {
    const api = createApiClient(req.authToken);

    try {
        const { data } = await api.post(`/api/invoices/${req.params.id}/razorpay-order`);
        return res.json(data);
    } catch (err) {
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Unable to initiate Razorpay order.')
        });
    }
});

router.post('/invoices/:id/simulate-payment', async (req, res) => {
    const secret = process.env.RAZORPAY_WEBHOOK_SECRET || 'pgms_dev_razorpay_webhook_secret_2026';
    const orderId = req.body.orderId;
    const amountInPaise = Number(req.body.amountInPaise);
    const method = req.body.method || 'upi';

    if (!orderId || !Number.isFinite(amountInPaise) || amountInPaise <= 0) {
        setFlash(res, 'danger', 'Invalid simulated payment parameters.');
        return res.redirect('/guest');
    }

    const payload = JSON.stringify({
        event: 'payment.captured',
        payload: {
            payment: {
                entity: {
                    id: `pay_sim_${crypto.randomBytes(8).toString('hex')}`,
                    order_id: orderId,
                    amount: Math.round(amountInPaise),
                    method,
                    notes: {
                        invoiceId: String(req.params.id)
                    }
                }
            }
        }
    });

    const signature = crypto
        .createHmac('sha256', secret)
        .update(payload)
        .digest('hex');

    try {
        const api = createApiClient();
        await api.post('/api/webhooks/razorpay', payload, {
            headers: {
                'Content-Type': 'application/json',
                'X-Razorpay-Signature': signature
            },
            transformRequest: [(data) => data]
        });
        setFlash(res, 'success', 'Online payment captured and receipt generated!');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Simulated Razorpay capture failed.'));
    }

    return res.redirect('/guest');
});

router.post('/invoices/:id/cashfree-order', async (req, res) => {
    const api = createApiClient(req.authToken);
    const returnUrl = `${req.protocol}://${req.get('host')}/guest/payments/cashfree/return?order_id={order_id}`;

    try {
        const { data } = await api.post(`/api/invoices/${req.params.id}/cashfree-order`, { returnUrl });
        return res.json(data);
    } catch (err) {
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Unable to initiate Cashfree order.')
        });
    }
});

router.get('/payments/cashfree/return', async (req, res) => {
    const orderId = String(req.query.order_id || req.query.orderId || '').trim();
    if (!orderId) {
        setFlash(res, 'danger', 'Cashfree return callback is missing order_id.');
        return res.redirect('/guest');
    }

    const api = createApiClient(req.authToken);
    try {
        const { data } = await api.post('/api/invoices/cashfree/verify', { orderId });
        if (data.status === 'paid' || data.status === 'already_processed') {
            setFlash(
                res,
                'success',
                `Cashfree payment verified (${data.paymentId || orderId})! Invoice status: ${data.invoiceStatus}.`
            );
        } else {
            setFlash(
                res,
                'warning',
                `Cashfree order ${data.orderId} status is ${data.orderStatus || 'PENDING'}.`
            );
        }
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to verify Cashfree payment status.'));
    }

    return res.redirect('/guest');
});

router.post('/invoices/:id/simulate-cashfree-payment', async (req, res) => {
    const secret = process.env.CASHFREE_WEBHOOK_SECRET || 'pgms_dev_cashfree_webhook_secret_2026';
    const orderId = String(req.body.orderId || '').trim();
    const amount = Number(req.body.amount);
    const paymentGroup = String(req.body.paymentGroup || 'upi').trim();

    if (!orderId || !Number.isFinite(amount) || amount <= 0) {
        setFlash(res, 'danger', 'Invalid simulated Cashfree payment parameters.');
        return res.redirect('/guest');
    }

    const timestamp = String(Date.now());
    const payload = JSON.stringify({
        type: 'PAYMENT_SUCCESS_WEBHOOK',
        data: {
            order: {
                order_id: orderId,
                order_amount: Number(amount.toFixed(2)),
                order_currency: 'INR',
                order_tags: {
                    invoiceId: String(req.params.id)
                }
            },
            payment: {
                cf_payment_id: `cf_pay_sim_${crypto.randomBytes(6).toString('hex')}`,
                payment_status: 'SUCCESS',
                payment_amount: Number(amount.toFixed(2)),
                payment_group: paymentGroup
            }
        }
    });

    const signature = crypto
        .createHmac('sha256', secret)
        .update(`${timestamp}${payload}`)
        .digest('base64');

    try {
        const api = createApiClient();
        await api.post('/api/webhooks/cashfree', payload, {
            headers: {
                'Content-Type': 'application/json',
                'x-webhook-timestamp': timestamp,
                'x-webhook-signature': signature
            },
            transformRequest: [(data) => data]
        });
        setFlash(res, 'success', 'Cashfree payment captured and receipt generated!');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Simulated Cashfree capture failed.'));
    }

    return res.redirect('/guest');
});

router.post('/onboarding-payments/:id/verify', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        const { data } = await api.post(`/api/onboarding-payments/${req.params.id}/verify`);
        if (data.resultStatus === 'paid' || data.resultStatus === 'already_paid') {
            setFlash(
                res,
                'success',
                `Payment verified as Paid (${data.payment.transactionId || data.payment.cashfreeLinkId}).`
            );
        } else {
            setFlash(
                res,
                'warning',
                `Cashfree payment status is ${data.cashfreeLinkStatus || 'ACTIVE'} (still Pending).`
            );
        }
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to verify Cashfree payment status.'));
    }

    return res.redirect('/guest');
});

module.exports = router;
