package de.dx8.monitor

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Typeface
import android.view.View

/**
 * Spannung im Batteriesymbol: Rahmen mit Pol, Fuellbalken im Verhaeltnis zur Zielspannung ([fill] 0..1),
 * Wert ([text]) in der Mitte.
 */
class BatteryView(ctx: Context) : View(ctx) {
    var fill = 0f
        set(v) { if (field != v) { field = v; invalidate() } }
    var text = ""
        set(v) { if (field != v) { field = v; invalidate() } }

    private val frame = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE }
    private val pole = Paint(Paint.ANTI_ALIAS_FLAG)
    private val bar = Paint(Paint.ANTI_ALIAS_FLAG)
    private val label = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        typeface = Typeface.create(Typeface.MONOSPACE, Typeface.BOLD); textAlign = Paint.Align.CENTER
    }
    private val r = RectF()

    override fun onDraw(c: Canvas) {
        super.onDraw(c)
        val d = resources.displayMetrics.density
        val stroke = 2f * d
        val poleW = 5f * d
        val w = width - poleW; val h = height.toFloat()
        frame.strokeWidth = stroke
        frame.color = Ui.t.text; frame.alpha = 150
        pole.color = Ui.t.text; pole.alpha = 150
        bar.color = if (fill < 0.15f) Ui.t.warn else Ui.t.ok; bar.alpha = 115
        // Rahmen und Pol
        r.set(stroke / 2, stroke / 2, w - stroke / 2, h - stroke / 2)
        c.drawRoundRect(r, 7f * d, 7f * d, frame)
        r.set(w, h * 0.3f, w + poleW, h * 0.7f)
        c.drawRoundRect(r, 2f * d, 2f * d, pole)
        // Fuellbalken
        val pad = stroke + 2f * d
        val inner = w - 2 * pad
        if (fill > 0f) {
            r.set(pad, pad, pad + inner * fill.coerceIn(0f, 1f), h - pad)
            c.drawRoundRect(r, 4f * d, 4f * d, bar)
        }
        // Wert
        label.color = Ui.t.text
        label.textSize = h * 0.5f
        c.drawText(text, w / 2, h / 2 - (label.descent() + label.ascent()) / 2, label)
    }
}
