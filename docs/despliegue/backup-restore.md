# Backup & Restore — Procedimientos Operativos

> **Objetivo**: Recuperación ante desastres (RPO < 24h, RTO < 2h) para PostgreSQL + archivos (PDFs facturas).
> **Aplicable**: AWS RDS (producción SaaS) + On-Prem (licencia perpetua).

---

## 1. Estrategia de Backup

| Capa | Qué | Frecuencia | Retención | Destino |
|------|-----|------------|-----------|---------|
| **RDS** | Snapshots automáticos | Diario (ventana 03:00-04:00) | 7 días (Free Tier) / 30 días (pago) | AWS RDS (managed) |
| **RDS** | Point-in-Time Recovery (PITR) | Continuo (WAL) | 7 días | AWS RDS |
| **RDS** | `pg_dump` lógico (schema + data) | Diario 02:00 UTC | 30 días | S3 `enlatado-backups/db/` |
| **Archivos** | PDFs facturas (S3) | Versioning automático | 90 días → Glacier | S3 `enlatado-pdfs/` |
| **Config** | `.env`, `docker-compose.yml`, `Caddyfile`, secrets refs | En cada deploy | Git history | GitHub repo |

---

## 2. Backup Automatizado en AWS (RDS + S3)

### 2.1 RDS Automated Backups (Ya configurado en `aws-setup.md`)

```bash
# Verificar configuración actual
aws rds describe-db-instances --db-instance-identifier enlatado-db \
  --query 'DBInstances[0].[BackupRetentionPeriod,PreferredBackupWindow,PreferredMaintenanceWindow]'
```

### 2.2 pg_dump diario a S3 (Lambda + EventBridge)

**Infraestructura:** Lambda (Python) → EventBridge (cron 02:00 UTC) → S3

```python
# lambda/backup_pg_dump.py
import os
import subprocess
import boto3
from datetime import datetime

s3 = boto3.client('s3')
secrets = boto3.client('secretsmanager')

DB_SECRET_ARN = os.environ['DB_SECRET_ARN']
BUCKET = os.environ['BACKUP_BUCKET']
PREFIX = os.environ.get('BACKUP_PREFIX', 'db/')

def get_db_password():
    resp = secrets.get_secret_value(SecretId=DB_SECRET_ARN)
    return resp['SecretString']

def lambda_handler(event, context):
    password = get_db_password()
    timestamp = datetime.utcnow().strftime('%Y%m%d_%H%M%S')
    filename = f"enlatado_{timestamp}.dump.gz"
    s3_key = f"{PREFIX}{filename}"

    # pg_dump con compresión gzip
    # Requiere layer con postgresql-client o usar imagen custom
    cmd = [
        'pg_dump',
        '-h', os.environ['DB_HOST'],
        '-U', 'enlatado',
        '-d', 'enlatado',
        '-Fc',  # Formato custom (comprimido, paralelo restore)
        '-Z', '9',  # Compresión máxima
        '--no-owner',
        '--no-privileges',
    ]
    env = os.environ.copy()
    env['PGPASSWORD'] = password

    try:
        # Stream directo a S3 (sin disco intermedio)
        proc = subprocess.run(cmd, env=env, capture_output=True, check=True)
        s3.put_object(Bucket=BUCKET, Key=s3_key, Body=proc.stdout)
        print(f"✅ Backup subido: s3://{BUCKET}/{s3_key} ({len(proc.stdout)} bytes)")
    except subprocess.CalledProcessError as e:
        print(f"❌ pg_dump falló: {e.stderr.decode()}")
        raise

    # Limpieza: borrar backups > 30 días
    cutoff = datetime.utcnow().timestamp() - (30 * 86400)
    paginator = s3.get_paginator('list_objects_v2')
    for page in paginator.paginate(Bucket=BUCKET, Prefix=PREFIX):
        for obj in page.get('Contents', []):
            if obj['LastModified'].timestamp() < cutoff:
                s3.delete_object(Bucket=BUCKET, Key=obj['Key'])
                print(f"🗑️ Borrado antiguo: {obj['Key']}")

    return {'status': 'ok', 'file': s3_key}
```

**Despliegue Lambda:**

```bash
# Crear layer con postgresql-client (o usar container image)
# Zip del código
cd lambda && zip -r ../backup_pg_dump.zip . && cd ..

aws lambda create-function \
  --function-name enlatado-backup-pg-dump \
  --runtime python3.11 \
  --handler backup_pg_dump.lambda_handler \
  --zip-file fileb://backup_pg_dump.zip \
  --role arn:aws:iam::ACCOUNT:role/lambda-backup-role \
  --environment Variables={DB_SECRET_ARN=arn:aws:secretsmanager:...:secret:enlatado/prod/db-password,BACKUP_BUCKET=enlatado-backups-ACCOUNT,BACKUP_PREFIX=db/} \
  --timeout 300 \
  --memory-size 512

# EventBridge rule (cron 02:00 UTC)
aws events put-rule \
  --name enlatado-backup-daily \
  --schedule-expression "cron(0 2 * * ? *)" \
  --state ENABLED

aws events put-targets \
  --rule enlatado-backup-daily \
  --targets Id=1,Arn=arn:aws:lambda:us-east-1:ACCOUNT:function:enlatado-backup-pg-dump

aws lambda add-permission \
  --function-name enlatado-backup-pg-dump \
  --statement-id allow-eventbridge \
  --action lambda:InvokeFunction \
  --principal events.amazonaws.com \
  --source-arn arn:aws:events:us-east-1:ACCOUNT:rule/enlatado-backup-daily
```

**IAM Role para Lambda (`lambda-backup-role`):**

```json
{
  "Version": "2012-10-17",
  "Statement": [
    { "Effect": "Allow", "Action": ["logs:CreateLogGroup", "logs:CreateLogStream", "logs:PutLogEvents"], "Resource": "arn:aws:logs:*:*:*" },
    { "Effect": "Allow", "Action": ["secretsmanager:GetSecretValue"], "Resource": "arn:aws:secretsmanager:*:*:secret:enlatado/prod/db-password*" },
    { "Effect": "Allow", "Action": ["s3:PutObject", "s3:DeleteObject", "s3:ListBucket"], "Resource": ["arn:aws:s3:::enlatado-backups-*", "arn:aws:s3:::enlatado-backups-*/*"] },
    { "Effect": "Allow", "Action": ["rds:DescribeDBInstances"], "Resource": "*" }
  ]
}
```

---

## 3. Restore Procedures

### 3.1 Restore desde RDS Snapshot (Más rápido, RTO ~15 min)

```bash
# 1. Listar snapshots disponibles
aws rds describe-db-snapshots \
  --db-instance-identifier enlatado-db \
  --snapshot-type automated \
  --query 'DBSnapshots[*].[DBSnapshotIdentifier,SnapshotCreateTime,Status]' \
  --output table

# 2. Restaurar a NUEVA instancia (no sobreescribe la actual)
SNAPSHOT_ID=enlatado-db-2024-01-15-03-00
aws rds restore-db-instance-from-db-snapshot \
  --db-instance-identifier enlatado-db-restored \
  --db-snapshot-identifier $SNAPSHOT_ID \
  --db-instance-class db.t3.micro \
  --db-subnet-group-name enlatado-db-subnet-group \
  --vpc-security-group-ids $RDS_SG \
  --db-parameter-group-name enlatado-pg16-params \
  --deletion-protection \
  --storage-encrypted

# 3. Esperar disponible
aws rds wait db-instance-available --db-instance-identifier enlatado-db-restored

# 4. Cambiar DNS / Connection String en Secrets Manager / Parameter Store
#    Actualizar ENLATADO_DB_HOST al nuevo endpoint
# 5. Verificar app conecta OK
# 6. (Opcional) Renombrar instancias: vieja → -old, nueva → enlatado-db
```

### 3.2 Restore Point-in-Time (PITR) — A cualquier segundo (RPO ~5 min)

```bash
# Restaurar a timestamp específico (ej: antes de DELETE accidental)
TARGET_TIME="2024-01-15T10:30:00.000Z"  # UTC

aws rds restore-db-instance-to-point-in-time \
  --source-db-instance-identifier enlatado-db \
  --target-db-instance-identifier enlatado-db-pitr \
  --restore-time $TARGET_TIME \
  --db-instance-class db.t3.micro \
  --db-subnet-group-name enlatado-db-subnet-group \
  --vpc-security-group-ids $RDS_SG \
  --db-parameter-group-name enlatado-pg16-params \
  --deletion-protection \
  --storage-encrypted
```

### 3.3 Restore desde pg_dump (S3) — Para migración / on-prem / otra cuenta

```bash
# 1. Descargar backup más reciente
aws s3 ls s3://enlatado-backups-ACCOUNT/db/ --recursive | sort | tail -1
# 2024-01-15 02:00:00  12456789 db/enlatado_20240115_020000.dump.gz

aws s3 cp s3://enlatado-backups-ACCOUNT/db/enlatado_20240115_020000.dump.gz .

# 2. Descomprimir (formato custom ya comprimido, pero gzip extra)
gunzip enlatado_20240115_020000.dump.gz

# 3. Crear BD destino vacía (local Docker o RDS nuevo)
createdb -h localhost -U enlatado -p 5432 enlatado_restore

# 4. Restaurar con pg_restore (paralelo, limpio)
pg_restore -h localhost -U enlatado -p 5432 -d enlatado_restore \
  -j 4 \                    # 4 jobs paralelos
  --clean \                 # DROP antes de CREATE
  --no-owner \              # Ignorar owners originales
  --no-privileges \         # Ignorar GRANTs
  --if-exists \             # IF EXISTS en DROP
  enlatado_20240115_020000.dump

# 5. Verificar
psql -h localhost -U enlatado -d enlatado_restore -c "SELECT count(*) FROM productos;"
```

---

## 4. Restore de Archivos (PDFs Facturas en S3)

### 4.1 Versioning (Ya habilitado en `aws-setup.md`)

```bash
# Listar versiones de un objeto
aws s3api list-object-versions --bucket enlatado-pdfs-ACCOUNT --prefix facturas/2024/01/FA-0001.pdf

# Restaurar versión anterior
aws s3api copy-object \
  --bucket enlatado-pdfs-ACCOUNT \
  --copy-source enlatado-pdfs-ACCOUNT/facturas/2024/01/FA-0001.pdf?versionId=VERSION_ID_ANTERIOR \
  --key facturas/2024/01/FA-0001.pdf
```

### 4.2 Recuperación masiva (sync desde S3 a local)

```bash
# Descargar todos los PDFs de un mes
aws s3 sync s3://enlatado-pdfs-ACCOUNT/facturas/2024/01/ ./facturas_2024_01/ --include "*.pdf"

# Verificar integridad (checksum)
find ./facturas_2024_01 -name "*.pdf" -exec sha256sum {} \; > checksums.txt
```

---

## 5. Test de Restore (OBLIGATORIO mensual)

> **Regla**: Un backup que no se testea no existe.

### 5.1 Checklist mensual (calendar reminder)

```bash
# 1. Crear instancia temporal de test
aws rds restore-db-instance-from-db-snapshot \
  --db-instance-identifier enlatado-db-restore-test-$(date +%Y%m%d) \
  --db-snapshot-identifier $(aws rds describe-db-snapshots --db-instance-identifier enlatado-db --snapshot-type automated --query 'sort_by(DBSnapshots, &SnapshotCreateTime)[-1].DBSnapshotIdentifier' --output text) \
  --db-instance-class db.t3.micro \
  --db-subnet-group-name enlatado-db-subnet-group \
  --vpc-security-group-ids $RDS_SG

# 2. Esperar disponible (5-10 min)
aws rds wait db-instance-available --db-instance-identifier enlatado-db-restore-test-$(date +%Y%m%d)

# 3. Conectar y validar datos críticos
ENDPOINT=$(aws rds describe-db-instances --db-instance-identifier enlatado-db-restore-test-$(date +%Y%m%d) --query 'DBInstances[0].Endpoint.Address' --output text)

PGPASSWORD=$DB_PASSWORD psql -h $ENDPOINT -U enlatado -d enlatado -c "
  SELECT 'empresas' AS tabla, count(*) FROM empresas
  UNION ALL SELECT 'sucursales', count(*) FROM sucursales
  UNION ALL SELECT 'productos', count(*) FROM productos
  UNION ALL SELECT 'ventas', count(*) FROM ventas
  UNION ALL SELECT 'facturas_afip', count(*) FROM facturas_afip;
"

# 4. Verificar una factura AFIP (XML + CAE)
PGPASSWORD=$DB_PASSWORD psql -h $ENDPOINT -U enlatado -d enlatado -c "
  SELECT v.id, f.cae, f.vencimiento_cae, f.xml_response IS NOT NULL as tiene_xml
  FROM ventas v JOIN facturas_afip f ON f.venta_id = v.id
  ORDER BY v.fecha DESC LIMIT 5;
"

# 5. LIMPIAR (importante: no dejar instancias test corriendo $$)
aws rds delete-db-instance --db-instance-identifier enlatado-db-restore-test-$(date +%Y%m%d) --skip-final-snapshot
```

### 5.2 Registro de test (documentar en `logs/restore-tests.md`)

```markdown
# Restore Test Log

| Fecha | Tipo | Snapshot/Backup | Duración | Registros verificados | Resultado | Responsable |
|-------|------|-----------------|----------|----------------------|-----------|-------------|
| 2024-01-15 | RDS Snapshot | enlatado-db-2024-01-15-03-00 | 12 min | 1,247 ventas, 89 facturas | ✅ OK | Tomás |
| 2024-02-01 | PITR | 2024-02-01T10:00:00Z | 18 min | 1,252 ventas | ✅ OK | Tomás |
| 2024-03-01 | pg_dump S3 | enlatado_20240301_020000.dump | 8 min | Full schema + data | ✅ OK | Tomás |
```

---

## 6. On-Prem (Licencia Perpetua) — Backup Local

### 6.1 Script diario (cron 02:00)

```bash
# /opt/enlatado/backup.sh (chmod +x)
#!/bin/bash
set -euo pipefail

BACKUP_DIR="/opt/enlatado/backups"
DATE=$(date +%Y%m%d_%H%M%S)
RETENTION_DAYS=30

mkdir -p $BACKUP_DIR

# 1. pg_dump (Docker)
docker exec enlatado-postgres pg_dump -U enlatado -d enlatado -Fc -Z9 --no-owner --no-privileges \
  > $BACKUP_DIR/enlatado_$DATE.dump

# 2. Comprimir y checksum
gzip -9 $BACKUP_DIR/enlatado_$DATE.dump
sha256sum $BACKUP_DIR/enlatado_$DATE.dump.gz > $BACKUP_DIR/enlatado_$DATE.dump.gz.sha256

# 3. Backup archivos (PDFs generados localmente)
tar -czf $BACKUP_DIR/pdfs_$DATE.tar.gz -C /opt/enlatado/data pdfs/

# 4. Limpieza antigua
find $BACKUP_DIR -name "enlatado_*.dump.gz" -mtime +$RETENTION_DAYS -delete
find $BACKUP_DIR -name "pdfs_*.tar.gz" -mtime +$RETENTION_DAYS -delete

# 5. (Opcional) Subir a NAS / disco externo / cloud
# rsync -avz $BACKUP_DIR/ user@nas:/backups/enlatado/

echo "✅ Backup completado: $BACKUP_DIR/enlatado_$DATE.dump.gz"
```

### 6.2 Crontab

```bash
# crontab -e (usuario root o ubuntu)
0 2 * * * /opt/enlatado/backup.sh >> /var/log/enlatado-backup.log 2>&1
```

### 6.3 Restore On-Prem

```bash
# 1. Parar API
docker compose stop api

# 2. Restaurar BD
gunzip -c /opt/enlatado/backups/enlatado_20240115_020000.dump.gz | \
  docker exec -i enlatado-postgres pg_restore -U enlatado -d enlatado -j 4 --clean --no-owner --no-privileges --if-exists

# 3. Restaurar PDFs
tar -xzf /opt/enlatado/backups/pdfs_20240115_020000.tar.gz -C /opt/enlatado/data/

# 4. Levantar API
docker compose up -d api

# 5. Verificar
curl -f http://localhost:8080/health/ready
```

---

## 7. Disaster Recovery Runbook (1-página)

```
===========================================================
           ECOMMERCE ENLATADO — DISASTER RECOVERY
===========================================================

ESCENARIO 1: RDS caído / corrupto (AZ failure)
-----------------------------------------------------------
1. Verificar AWS Health Dashboard / RDS Console
2. Si Multi-AZ: Failover automático (60-120 seg)
3. Si Single-AZ (Free Tier):
   a. Restaurar último snapshot: `aws rds restore-db-instance-from-db-snapshot ...`
   b. Actualizar DNS / Secret Manager con nuevo endpoint
   c. Reiniciar API: `docker compose restart api`
   d. Verificar /health/ready
RTO: ~15 min | RPO: < 24h (último snapshot)

ESCENARIO 2: DELETE / UPDATE masivo accidental (DBA error)
-----------------------------------------------------------
1. Identificar timestamp exacto del incidente
2. PITR a nuevo instancia: `aws rds restore-db-instance-to-point-in-time --restore-time "2024-01-15T10:29:00Z"`
3. Validar datos en instancia restaurada
4. Switchover DNS / Connection String
RTO: ~20 min | RPO: < 5 min

ESCENARIO 3: EC2 instance failure / terminada
-----------------------------------------------------------
1. Auto Scaling Group (si configurado) → lanza nueva
2. Si manual: User Data script vuelve a levantar todo (docker compose pull + up)
3. Caddy obtiene certs automáticamente
RTO: ~5 min | RPO: 0 (BD en RDS separado)

ESCENARIO 4: Región AWS caída (us-east-1 down)
-----------------------------------------------------------
⚠️ Free Tier NO tiene multi-región. Requiere planificación previa:
- Réplica RDS Cross-Region (costo extra)
- Backups S3 Cross-Region Replication
- DNS failover Route53
RTO: Horas | RPO: Según réplica

===========================================================
CONTACTOS: Tomás (dev) | AWS Support (si Business/Enterprise)
===========================================================
```

---

## 8. Referencias

- [RDS Backup & Restore](https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/USER_PostgreSQL.Backup.html)
- [pg_dump / pg_restore](https://www.postgresql.org/docs/16/app-pgdump.html)
- [S3 Versioning](https://docs.aws.amazon.com/AmazonS3/latest/userguide/Versioning.html)
- [Lambda + EventBridge Scheduling](https://docs.aws.amazon.com/eventbridge/latest/userguide/eb-create-rule-schedule.html)