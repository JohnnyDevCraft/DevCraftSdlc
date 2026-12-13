import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';
import fixture from '../../../../../tests/fixtures/validation-display.json';
import { Validation } from '../core/models';
import { ValidationEvidenceComponent } from './validation-evidence.component';

// TEST-515 (WI-145 R34, R42): the same lines as the CLI, from one fixture.
describe('ValidationEvidenceComponent', () => {
  for (const row of fixture.rows) {
    it(row.name, async () => {
      const f = TestBed.createComponent(ValidationEvidenceComponent);
      f.componentRef.setInput('validation', row.validation as Validation);
      await f.whenStable();

      const lines = [...(f.nativeElement as HTMLElement).querySelectorAll('[data-line]')].map((e) => e.textContent!.replace(/\s+/g, ' ').trim());

      expect(lines).toEqual(row.lines);
    });
  }
});
