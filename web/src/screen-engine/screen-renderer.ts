import { Component, input, output, signal } from '@angular/core';
import { commandValues, fieldState } from './field-rules';
import type { Field, ScreenDefinition, Values } from './field-rules';

@Component({
  selector: 'estr-screen',
  template: `
    <form (submit)="submit($event)">
      <fieldset [disabled]="disabled()">
        <legend>{{ screen().title.ar }}</legend>
        @for (section of screen().header; track section.section) {
          <div class="section-title">{{ section.title.ar }}</div>
          @for (field of section.fields; track field.name) {
            @let state = resolve(field);
            @if (state !== 'hidden') {
              <label [class.highlight]="state === 'highlight'">
                <span>{{ field.label.ar }} @if (state === 'required') { <small>مطلوب</small> }</span>
                @if (state === 'display') {
                  <output>{{ values()[field.name] || '—' }}</output>
                } @else {
                  @switch (field.type) {
                    @case ('select') {
                      <select #select [value]="values()[field.name] || ''" [required]="state === 'required'"
                              (change)="update(field.name, select.value)">
                        <option value="">اختر من القائمة</option>
                        @for (option of field.options; track option.value) {
                          <option [value]="option.value">{{ option.label.ar }}</option>
                        }
                      </select>
                    }
                    @case ('textarea') {
                      <textarea #area rows="3" [value]="values()[field.name] || ''" [required]="state === 'required'"
                                (input)="update(field.name, area.value)"></textarea>
                    }
                    @default {
                      <input #entry type="text" [attr.inputmode]="field.type === 'money' ? 'decimal' : 'text'"
                             [attr.dir]="field.type === 'money' ? 'ltr' : 'auto'" [value]="values()[field.name] || ''"
                             [required]="state === 'required'" (input)="update(field.name, entry.value)">
                    }
                  }
                }
              </label>
            }
          }
        }
        @if (screen().actions.includes('submit')) {
          <button class="primary" type="submit">{{ submitLabel() }}</button>
        }
      </fieldset>
    </form>
  `
})
export class ScreenRenderer {
  readonly screen = input.required<ScreenDefinition>();
  readonly submitLabel = input('إرسال القرار');
  readonly disabled = input(false);
  readonly submitted = output<Values>();
  protected readonly values = signal<Values>({});

  protected resolve(field: Field) {
    return fieldState(this.screen(), field, this.values());
  }
  protected update(name: string, value: string) {
    this.values.update(previous => ({ ...previous, [name]: value }));
  }
  protected submit(event: Event) {
    event.preventDefault();
    if (!this.disabled()) this.submitted.emit(commandValues(this.screen(), this.values()));
  }
}
