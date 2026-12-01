package br.com.nuvemjti.softphone;

import android.content.Context;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.TextView;

final class PhoneDesign {
    static final int LIME = 0xffc9dc55;
    static final int WHITE = Color.WHITE;
    static final int CALL_TEXT = 0xfff1e7f7;
    static final int CALL_BUTTON = 0xff4b315f;
    static final int CALL_SELECTED = 0xff6b4884;
    static final int DANGER = 0xffac304c;
    final int canvas, surface, soft, line, ink, muted, accent;
    private final Context context;

    PhoneDesign(Context context, boolean dark) {
        this.context = context;
        canvas = dark ? 0xff191320 : 0xfff5f1f8;
        surface = dark ? 0xff251c30 : WHITE;
        soft = dark ? 0xff382a47 : 0xfff2eaf8;
        line = dark ? 0xff4a3b58 : 0xffe6d9ed;
        ink = dark ? 0xfffbf3ff : 0xff21132f;
        muted = dark ? 0xffd3c2df : 0xff63546e;
        accent = dark ? 0xffe7aaff : 0xff7726a3;
    }

    int dp(float amount) { return Math.round(amount * context.getResources().getDisplayMetrics().density); }

    GradientDrawable shape(int color, int radius, int stroke) {
        GradientDrawable shape = new GradientDrawable();
        shape.setColor(color);
        shape.setCornerRadius(dp(radius));
        if (stroke != Color.TRANSPARENT) shape.setStroke(dp(1), stroke);
        return shape;
    }

    TextView text(String label, float size, int color, boolean bold) {
        TextView text = new TextView(context);
        text.setText(label);
        text.setTextSize(size);
        text.setTextColor(color);
        text.setTypeface(Typeface.create("sans-serif", bold ? Typeface.BOLD : Typeface.NORMAL));
        text.setGravity(Gravity.CENTER_VERTICAL);
        return text;
    }

    void button(Button button, int background, int foreground, int stroke, int corner) {
        button.setAllCaps(false);
        button.setTextSize(13);
        button.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        button.setLetterSpacing(0);
        button.setMinWidth(0);
        button.setMinimumWidth(0);
        button.setMinHeight(dp(48));
        button.setMinimumHeight(dp(48));
        button.setPadding(dp(5), dp(4), dp(5), dp(4));
        button.setStateListAnimator(null);
        button.setBackgroundTintList(null);
        button.setBackground(new RippleDrawable(ColorStateList.valueOf(0x27a571bd),
            shape(background, corner, stroke), shape(WHITE, corner, Color.TRANSPARENT)));
        button.setTextColor(foreground);
        enabled(button, button.isEnabled());
    }

    void icon(Button button, int resource, int tint) {
        Drawable image = context.getDrawable(resource).mutate();
        image.setTint(tint);
        image.setBounds(0, 0, dp(22), dp(22));
        button.setCompoundDrawablePadding(dp(4));
        button.setCompoundDrawables(null, image, null, null);
        button.setMinimumHeight(dp(64));
    }

    void enabled(View view, boolean enabled) {
        view.setEnabled(enabled);
        view.setAlpha(enabled ? 1f : .55f);
    }

    void input(EditText input) {
        input.setTextColor(ink);
        input.setHintTextColor(muted);
        input.setPadding(dp(14), dp(5), dp(14), dp(5));
        input.setMinimumHeight(dp(48));
        input.setBackground(shape(surface, 13, line));
    }
}
