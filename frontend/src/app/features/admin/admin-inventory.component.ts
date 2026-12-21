import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { DrugDto, InventoryDto, SupplierDto } from '../../core/models/drug.model';
import { DrugService } from '../../core/services/drug.service';
import { InventoryService } from '../../core/services/inventory.service';
import { SupplierService } from '../../core/services/supplier.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';

@Component({
  selector: 'app-admin-inventory',
  standalone: true,
  imports: [ReactiveFormsModule, CurrencyPipe, DatePipe],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Inventory &amp; Stock Inward</h1>
        <p class="page-subtitle">Record incoming stock shipments and review supply history</p>
      </div>
      <button type="button" class="btn btn-primary" (click)="openInwardModal()">+ Record Stock Inward</button>
    </div>

    <div class="card">
      @if (loading()) {
        <div class="loading-state">Loading inventory records...</div>
      } @else if (records().length === 0) {
        <div class="empty-state">No stock inward records found.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>ID</th>
                <th>Drug</th>
                <th>Supplier</th>
                <th>Purchase Price</th>
                <th>Qty Supplied</th>
                <th>Supply Date</th>
              </tr>
            </thead>
            <tbody>
              @for (r of records(); track r.inventoryId) {
                <tr>
                  <td>#{{ r.inventoryId }}</td>
                  <td><strong>{{ r.drugName }}</strong></td>
                  <td>{{ r.supplierName }}</td>
                  <td>{{ r.purchasePrice | currency:'INR' }}</td>
                  <td>{{ r.quantitySupplied }}</td>
                  <td>{{ r.supplyDate | date:'mediumDate' }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>

    @if (modalOpen()) {
      <div class="modal-backdrop">
        <div class="modal-card">
          <div class="modal-header">
            <h2 class="card-title">Record Stock Inward</h2>
            <button type="button" class="btn btn-secondary btn-sm" (click)="modalOpen.set(false)">✕</button>
          </div>

          @if (formError()) {
            <div class="alert alert-error">{{ formError() }}</div>
          }

          <form [formGroup]="form" (ngSubmit)="submitInward()">
            <div class="form-group">
              <label class="form-label">Supplier</label>
              <select class="form-control" formControlName="supplierId">
                <option [ngValue]="0" disabled>Select supplier...</option>
                @for (s of suppliers(); track s.supplierId) {
                  <option [ngValue]="s.supplierId">{{ s.supplierName }}</option>
                }
              </select>
            </div>

            <div class="form-group">
              <label class="form-label">Drug</label>
              <select class="form-control" formControlName="drugId">
                <option [ngValue]="0" disabled>Select drug...</option>
                @for (d of drugs(); track d.drugId) {
                  <option [ngValue]="d.drugId">{{ d.drugName }} (Current Stock: {{ d.quantity }})</option>
                }
              </select>
            </div>

            <div class="form-grid">
              <div class="form-group">
                <label class="form-label">Purchase Price (INR)</label>
                <input type="number" step="0.01" class="form-control" formControlName="purchasePrice" />
              </div>
              <div class="form-group">
                <label class="form-label">Quantity Supplied</label>
                <input type="number" class="form-control" formControlName="quantitySupplied" />
              </div>
            </div>

            <div class="form-group">
              <label class="form-label">Supply Date (optional)</label>
              <input type="date" class="form-control" formControlName="supplyDate" />
            </div>

            <div class="modal-footer">
              <button type="button" class="btn btn-secondary" (click)="modalOpen.set(false)">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="saving()">
                {{ saving() ? 'Recording...' : 'Add Stock' }}
              </button>
            </div>
          </form>
        </div>
      </div>
    }
  `,
})
export class AdminInventoryComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly inventoryService = inject(InventoryService);
  private readonly supplierService = inject(SupplierService);
  private readonly drugService = inject(DrugService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly modalOpen = signal(false);
  readonly formError = signal<string | null>(null);
  readonly records = signal<InventoryDto[]>([]);
  readonly suppliers = signal<SupplierDto[]>([]);
  readonly drugs = signal<DrugDto[]>([]);

  readonly form = this.fb.nonNullable.group({
    supplierId: [0, [Validators.required, Validators.min(1)]],
    drugId: [0, [Validators.required, Validators.min(1)]],
    purchasePrice: [1, [Validators.required, Validators.min(0.01)]],
    quantitySupplied: [10, [Validators.required, Validators.min(1)]],
    supplyDate: [''],
  });

  ngOnInit(): void {
    this.loadData();
  }

  loadData(): void {
    this.loading.set(true);
    forkJoin({
      records: this.inventoryService.getAll(),
      suppliers: this.supplierService.getAll(),
      drugs: this.drugService.getAll(),
    }).subscribe({
      next: ({ records, suppliers, drugs }) => {
        this.records.set(records);
        this.suppliers.set(suppliers);
        this.drugs.set(drugs);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load inventory data.'));
      },
    });
  }

  openInwardModal(): void {
    this.formError.set(null);
    this.form.reset({
      supplierId: 0,
      drugId: 0,
      purchasePrice: 1,
      quantitySupplied: 10,
      supplyDate: '',
    });
    this.modalOpen.set(true);
  }

  submitInward(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Please select a supplier, drug, valid price, and quantity.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    const raw = this.form.getRawValue();
    const dto = {
      supplierId: raw.supplierId,
      drugId: raw.drugId,
      purchasePrice: raw.purchasePrice,
      quantitySupplied: raw.quantitySupplied,
      supplyDate: raw.supplyDate ? raw.supplyDate : undefined,
    };

    this.inventoryService.addInward(dto).subscribe({
      next: () => {
        this.saving.set(false);
        this.modalOpen.set(false);
        this.toast.success('Stock inward recorded successfully.');
        this.loadData();
      },
      error: (err) => {
        this.saving.set(false);
        this.formError.set(extractApiError(err, 'Failed to record stock inward.'));
      },
    });
  }
}
