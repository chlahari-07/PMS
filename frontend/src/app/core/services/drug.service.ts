import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CreateDrugDto, DrugDto, UpdateDrugDto } from '../models/drug.model';

@Injectable({ providedIn: 'root' })
export class DrugService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/drugs';

  getAll(): Observable<DrugDto[]> {
    return this.http.get<DrugDto[]>(this.baseUrl);
  }

  getById(id: number): Observable<DrugDto> {
    return this.http.get<DrugDto>(`${this.baseUrl}/${id}`);
  }

  search(drugName: string): Observable<DrugDto[]> {
    const params = new HttpParams().set('drugName', drugName.trim());
    return this.http.get<DrugDto[]>(`${this.baseUrl}/search`, { params });
  }

  getLowStock(): Observable<DrugDto[]> {
    return this.http.get<DrugDto[]>(`${this.baseUrl}/low-stock`);
  }

  getExpired(): Observable<DrugDto[]> {
    return this.http.get<DrugDto[]>(`${this.baseUrl}/expired`);
  }

  create(dto: CreateDrugDto): Observable<DrugDto> {
    return this.http.post<DrugDto>(this.baseUrl, dto);
  }

  update(id: number, dto: UpdateDrugDto): Observable<DrugDto> {
    return this.http.put<DrugDto>(`${this.baseUrl}/${id}`, dto);
  }

  delete(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.baseUrl}/${id}`);
  }
}
