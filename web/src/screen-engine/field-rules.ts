export type FieldState = 'input' | 'required' | 'display' | 'hidden' | 'highlight';
interface Label { ar: string }
export interface Field {
  name: string;
  type: 'select' | 'textarea' | 'money' | 'text';
  label: Label;
  state: FieldState;
  options?: { value: string; label: Label }[];
}
export interface ScreenDefinition {
  id: string;
  version: number;
  title: Label;
  header: { section: string; title: Label; fields: Field[] }[];
  fieldRules: { when: { field: string; oneOf: string[] }; target: string; state: FieldState }[];
  actions: string[];
}
export type Values = Readonly<Record<string, string>>;

export function fieldState(screen: ScreenDefinition, field: Field, values: Values): FieldState {
  let state = field.state;
  for (const rule of screen.fieldRules) {
    const value = values[rule.when.field];
    if (rule.target === field.name && value !== undefined && rule.when.oneOf.includes(value)) {
      state = rule.state;
    }
  }
  return state;
}

export function commandValues(screen: ScreenDefinition, values: Values): Record<string, string> {
  const result: Record<string, string> = {};
  for (const section of screen.header) {
    for (const field of section.fields) {
      const state = fieldState(screen, field, values);
      if (state !== 'hidden' && state !== 'display') {
        result[field.name] = values[field.name] ?? '';
      }
    }
  }
  return result;
}
