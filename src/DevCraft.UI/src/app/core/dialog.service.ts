import { Injectable, signal } from '@angular/core';

export interface DialogRequest {
  kind: 'confirm' | 'prompt' | 'alert' | 'choose';
  title: string;
  message: string;
  confirmLabel: string;
  danger: boolean;
  /** prompt only */
  required: boolean;
  placeholder: string;
  initial: string;
  /** choose only: the options, the first preselected unless initial names one */
  options?: DialogOption[];
  resolve: (value: string | boolean | null) => void;
}

export interface DialogOption {
  value: string;
  label: string;
  detail?: string;
}

export interface Notice {
  id: number;
  kind: 'error' | 'info';
  text: string;
}

/**
 * In-app confirm / prompt / alert dialogs (Electron does not implement window.prompt) and transient notices.
 * Rendered by DialogHostComponent in the shell.
 */
@Injectable({ providedIn: 'root' })
export class DialogService {
  readonly current = signal<DialogRequest | null>(null);
  readonly notices = signal<Notice[]>([]);
  private nextId = 1;

  confirm(message: string, options: { title?: string; confirmLabel?: string; danger?: boolean } = {}): Promise<boolean> {
    return new Promise((resolve) =>
      this.current.set({
        kind: 'confirm',
        title: options.title ?? 'Confirm',
        message,
        confirmLabel: options.confirmLabel ?? 'Confirm',
        danger: options.danger ?? false,
        required: false,
        placeholder: '',
        initial: '',
        resolve: (v) => resolve(v === true),
      }),
    );
  }

  prompt(
    message: string,
    options: { title?: string; confirmLabel?: string; required?: boolean; placeholder?: string; initial?: string } = {},
  ): Promise<string | null> {
    return new Promise((resolve) =>
      this.current.set({
        kind: 'prompt',
        title: options.title ?? 'Input',
        message,
        confirmLabel: options.confirmLabel ?? 'OK',
        danger: false,
        required: options.required ?? false,
        placeholder: options.placeholder ?? '',
        initial: options.initial ?? '',
        resolve: (v) => resolve(typeof v === 'string' ? v : null),
      }),
    );
  }

  /** Pick one of several options (radio list); resolves the chosen value, or null when canceled. */
  choose(message: string, options: DialogOption[], settings: { title?: string; confirmLabel?: string; initial?: string } = {}): Promise<string | null> {
    return new Promise((resolve) =>
      this.current.set({
        kind: 'choose',
        title: settings.title ?? 'Choose',
        message,
        confirmLabel: settings.confirmLabel ?? 'OK',
        danger: false,
        required: true,
        placeholder: '',
        initial: settings.initial ?? options[0]?.value ?? '',
        options,
        resolve: (v) => resolve(typeof v === 'string' ? v : null),
      }),
    );
  }

  alert(message: string, title = 'Notice'): Promise<void> {
    return new Promise((resolve) =>
      this.current.set({
        kind: 'alert',
        title,
        message,
        confirmLabel: 'OK',
        danger: false,
        required: false,
        placeholder: '',
        initial: '',
        resolve: () => resolve(),
      }),
    );
  }

  close(value: string | boolean | null): void {
    const request = this.current();
    this.current.set(null);
    request?.resolve(value);
  }

  error(text: string): void {
    this.push('error', text);
  }

  info(text: string): void {
    this.push('info', text);
  }

  dismiss(id: number): void {
    this.notices.update((list) => list.filter((n) => n.id !== id));
  }

  private push(kind: Notice['kind'], text: string): void {
    const id = this.nextId++;
    this.notices.update((list) => [...list, { id, kind, text }]);
    setTimeout(() => this.dismiss(id), kind === 'error' ? 8000 : 4000);
  }
}
